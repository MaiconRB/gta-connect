using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using GtaConnect.Application.Common;
using GtaConnect.Application.Features.Auth;
using GtaConnect.Application.Features.Chat;
using GtaConnect.Application.Features.Feed;
using GtaConnect.Application.Features.Profile;
using GtaConnect.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GtaConnect.Integration.Tests;

[Collection(ApiCollection.Name)]
public class AccountSecurityTests(ApiFactory factory)
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [Fact]
    public async Task EmailDaListaDeModeradores_SemConfirmar_NaoDaAcesso()
    {
        await TestPlayer.RegisterAsync(factory, ApiFactory.UnconfirmedModeratorEmail);

        var auth = await (await TestPlayer.LoginAsync(factory, ApiFactory.UnconfirmedModeratorEmail)).ReadAsync<AuthResponseDto>();
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        Assert.False(auth.IsModerator);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/moderation/review")).StatusCode);
    }

    [Fact]
    public async Task CincoSenhasErradas_BloqueiamAteASenhaCerta()
    {
        var player = await TestPlayer.RegisterAsync(factory);
        for (var i = 0; i < 5; i++)
        {
            await TestPlayer.LoginAsync(factory, player.Auth.Email, "Errada123");
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await TestPlayer.LoginAsync(factory, player.Auth.Email)).StatusCode);
        // Quem já estava dentro não é derrubado por alguém errando a senha dele.
        Assert.Equal(HttpStatusCode.OK, (await player.Http.GetAsync("/api/profile/me")).StatusCode);
    }

    [Fact]
    public async Task RedefinirSenha_DerrubaSessoesAntigas_ELinkSoValeUmaVez()
    {
        var player = await TestPlayer.RegisterAsync(factory);
        var request = await RequestResetAsync(player, "NovaSenha456");

        var first = await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", request);
        var second = await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", request);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await player.Http.GetAsync("/api/profile/me")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TestPlayer.LoginAsync(factory, player.Auth.Email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TestPlayer.LoginAsync(factory, player.Auth.Email, "NovaSenha456")).StatusCode);
    }

    // Por WebSocket o token só é conferido ao conectar; com long polling (usado nos outros testes
    // de chat) cada envio é uma requisição nova e o problema não apareceria.
    [Fact]
    public async Task ChatJaAberto_ComSenhaTrocada_NaoEnviaMais()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/chat"), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) => await factory.Server.CreateWebSocketClient()
                    .ConnectAsync(new Uri($"{context.Uri}?access_token={ana.Auth.Token}"), cancellationToken);
            })
            .Build();
        await hub.StartAsync();
        await hub.InvokeAsync<MessageDto>("SendMessage", beto.ProfileId, "antes");

        await ResetPasswordAsync(ana, "NovaSenha456");

        await Assert.ThrowsAnyAsync<Exception>(() => hub.InvokeAsync<MessageDto>("SendMessage", beto.ProfileId, "depois"));
        Assert.Equal("antes", Assert.Single(await beto.Http.GetAsync<List<ConversationSummaryDto>>("/api/conversations")).LastMessageContent);
    }

    [Fact]
    public async Task EsqueciASenha_SemContaComOEmail_RespondeIgual()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequestDto("ninguem@teste.local"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task ExcluirConta_ApagaOsDados_EMantemANotaDadaAOutros()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var sessionId = await ana.LogSessionAsync(await ana.ConnectWithAsync(beto));
        await ana.RateAsync(sessionId, 5);
        await beto.RateAsync(sessionId, 4);
        await PostAsync(ana, "vai sumir", null);
        var avatarPath = new Uri((await UploadAvatarAsync(ana, Png)).AvatarPath!, UriKind.RelativeOrAbsolute);
        var avatarUrl = avatarPath.IsAbsoluteUri ? avatarPath.PathAndQuery : avatarPath.OriginalString;
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync(avatarUrl)).StatusCode);

        var wrong = await ana.Http.PostAsJsonAsync("/api/auth/delete-account", new DeleteAccountRequestDto("Errada123"));
        var right = await ana.Http.PostAsJsonAsync("/api/auth/delete-account", new DeleteAccountRequestDto(TestPlayer.Password));

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, right.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ana.Http.GetAsync("/api/profile/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await beto.Http.GetAsync($"/api/players/{ana.ProfileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync(avatarUrl)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Posts.AnyAsync(p => p.AuthorProfileId == ana.ProfileId));
        Assert.False(await db.Connections.AnyAsync(c => c.RequesterProfileId == ana.ProfileId));
        Assert.False(await db.Ratings.AnyAsync(r => r.RatedProfileId == ana.ProfileId));
        Assert.Equal(5, (await db.Ratings.SingleAsync(r => r.RatedProfileId == beto.ProfileId)).Score);

        // O e-mail fica livre para um novo cadastro, e as telas de Beto continuam abrindo.
        await TestPlayer.RegisterAsync(factory, ana.Auth.Email);
        foreach (var url in new[] { "/api/connections", "/api/conversations", "/api/notifications?page=1&pageSize=20", "/api/feed?page=1&pageSize=20", "/api/players" })
        {
            Assert.True((await beto.Http.GetAsync(url)).IsSuccessStatusCode, url);
        }
    }

    [Fact]
    public async Task Foto_ComConteudoFalso_Retorna400_EAVerdadeiraEntra()
    {
        var player = await TestPlayer.RegisterAsync(factory);
        var html = "<html><script>alert(1)</script></html>"u8.ToArray();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(player, "falsa", html)).StatusCode);
        Assert.EndsWith(".png", (await (await PostAsync(player, "de verdade", Png)).ReadAsync<PostSummaryDto>()).PhotoPath);
    }

    [Fact]
    public async Task AceitarPedidoDuasVezes_Retorna400_ENao500()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var connectionId = await ana.ConnectWithAsync(beto);

        Assert.Equal(HttpStatusCode.BadRequest, (await beto.Http.PostAsync($"/api/connections/{connectionId}/accept", null)).StatusCode);
    }

    [Fact]
    public async Task MuitasTentativasDeLogin_Retornam429()
    {
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:AuthPerMinute", "2"));
        var http = limited.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add((await http.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("ninguem@teste.local", "Errada123"))).StatusCode);
        }

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.TooManyRequests], statuses);
    }

    private async Task ResetPasswordAsync(TestPlayer player, string newPassword)
    {
        var request = await RequestResetAsync(player, newPassword);
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", request)).EnsureSuccessStatusCode();
    }

    private async Task<ResetPasswordRequestDto> RequestResetAsync(TestPlayer player, string newPassword)
    {
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequestDto(player.Auth.Email))).EnsureSuccessStatusCode();
        var link = Regex.Match(factory.Emails.LastBodyTo(player.Auth.Email), "redefinir-senha\\?userId=([^&]+)&token=([^\"]+)\"");
        return new ResetPasswordRequestDto(Guid.Parse(link.Groups[1].Value), Uri.UnescapeDataString(link.Groups[2].Value), newPassword);
    }

    private static async Task<ProfileResponseDto> UploadAvatarAsync(TestPlayer player, byte[] bytes)
    {
        using var form = new MultipartFormDataContent { { Jpeg(bytes), "file", "foto.jpg" } };
        return await (await player.Http.PostAsync("/api/profile/me/avatar", form)).ReadAsync<ProfileResponseDto>();
    }

    private static async Task<HttpResponseMessage> PostAsync(TestPlayer player, string content, byte[]? photo)
    {
        using var form = new MultipartFormDataContent { { new StringContent(content), "content" } };
        if (photo is not null)
        {
            form.Add(Jpeg(photo), "photo", "foto.jpg");
        }

        return await player.Http.PostAsync("/api/feed/posts", form);
    }

    // Sempre se declara JPEG: quem decide é o conteúdo, não o que o cliente diz.
    private static ByteArrayContent Jpeg(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return content;
    }
}
