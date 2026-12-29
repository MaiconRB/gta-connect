using System.Net;
using System.Net.Http.Json;
using GtaConnect.Application.Common;
using GtaConnect.Application.Features.Chat;
using GtaConnect.Application.Features.Feed;
using GtaConnect.Application.Features.Moderation;
using GtaConnect.Application.Features.ModerationReview;
using GtaConnect.Application.Features.PlayerSearch;
using GtaConnect.Domain.Enums;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace GtaConnect.Integration.Tests;

[Collection(ApiCollection.Name)]
public class SocialAndModerationTests(ApiFactory factory)
{
    [Fact]
    public async Task Chat_EntregaEmTempoReal_EControlaNaoLidas()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        await using var anaHub = await ConnectHubAsync(ana);
        await using var betoHub = await ConnectHubAsync(beto);
        var received = new TaskCompletionSource<MessageDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        betoHub.On<MessageDto>("ReceiveMessage", received.SetResult);

        var first = await anaHub.InvokeAsync<MessageDto>("SendMessage", beto.ProfileId, "Bora um heist?");
        var delivered = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        betoHub.Remove("ReceiveMessage");
        await anaHub.InvokeAsync<MessageDto>("SendMessage", beto.ProfileId, "Às 21h");

        Assert.Equal(first.Id, delivered.Id);
        var before = Assert.Single(await beto.Http.GetAsync<List<ConversationSummaryDto>>("/api/conversations"));
        Assert.Equal((2, "Às 21h"), (before.UnreadCount, before.LastMessageContent));

        await betoHub.InvokeAsync("MarkAsRead", first.ConversationId);

        Assert.Equal(0, Assert.Single(await beto.Http.GetAsync<List<ConversationSummaryDto>>("/api/conversations")).UnreadCount);
        var history = await beto.Http.GetAsync<PagedResultDto<MessageDto>>($"/api/conversations/{first.ConversationId}/messages?page=1&pageSize=20");
        Assert.Equal(["Às 21h", "Bora um heist?"], history.Items.Select(m => m.Content));
    }

    [Fact]
    public async Task Chat_ConversaAlheia_Retorna404_EBloqueadoNaoEnvia()
    {
        var (ana, beto, caio) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        await using var anaHub = await ConnectHubAsync(ana);
        var message = await anaHub.InvokeAsync<MessageDto>("SendMessage", beto.ProfileId, "oi");

        var intruder = await caio.Http.GetAsync($"/api/conversations/{message.ConversationId}/messages?page=1&pageSize=20");
        (await beto.Http.PostAsJsonAsync("/api/moderation/blocks", new BlockRequestDto(ana.ProfileId))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, intruder.StatusCode);
        await Assert.ThrowsAsync<HubException>(() => anaHub.InvokeAsync<MessageDto>("SendMessage", beto.ProfileId, "oi?"));
    }

    [Fact]
    public async Task Feed_DevolveDataEmUtc_EAlternaCurtida()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var post = await PostAsync(ana, "Primeiro post");

        var liked = await (await beto.Http.PostAsync($"/api/feed/posts/{post.Id}/like", null)).ReadAsync<LikeToggleResultDto>();
        var inFeed = (await beto.Http.GetAsync<PagedResultDto<PostSummaryDto>>("/api/feed?page=1&pageSize=50")).Items.Single(p => p.Id == post.Id);
        var unliked = await (await beto.Http.PostAsync($"/api/feed/posts/{post.Id}/like", null)).ReadAsync<LikeToggleResultDto>();

        Assert.Equal(new LikeToggleResultDto(true, 1), liked);
        Assert.True(inFeed.LikedByMe);
        // Sem o "Z" no JSON o navegador mostrava o horário 3 horas adiantado.
        Assert.Equal(DateTimeKind.Utc, inFeed.CreatedAtUtc.Kind);
        Assert.Equal(new LikeToggleResultDto(false, 0), unliked);
    }

    [Fact]
    public async Task Feed_ApagarPostDeOutraPessoa_Retorna404()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var post = await PostAsync(ana, "Meu post");

        Assert.Equal(HttpStatusCode.NotFound, (await beto.Http.DeleteAsync($"/api/feed/posts/{post.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ana.Http.DeleteAsync($"/api/feed/posts/{post.Id}")).StatusCode);
    }

    [Fact]
    public async Task Notificacoes_MarcarTodasComoLidas_ZeraOContador()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        await ana.LogSessionAsync(await ana.ConnectWithAsync(beto));

        Assert.Equal(2, await beto.Http.GetAsync<int>("/api/notifications/unread-count"));
        (await beto.Http.PostAsync("/api/notifications/read-all", null)).EnsureSuccessStatusCode();
        Assert.Equal(0, await beto.Http.GetAsync<int>("/api/notifications/unread-count"));
    }

    [Fact]
    public async Task Moderacao_DenunciaRevisaoEBanimento()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var moderator = await TestPlayer.RegisterModeratorAsync(factory);
        var betoPost = await PostAsync(beto, "Post do Beto");
        await beto.SetProfileAsync(Region.CentroOeste);
        Assert.Contains((await SearchCentroOesteAsync(ana)).Items, p => p.Id == beto.ProfileId);
        (await ana.Http.PostAsJsonAsync("/api/moderation/reports", new ReportRequestDto(beto.ProfileId, ReportReason.Assedio, "detalhes"))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await ana.Http.GetAsync("/api/moderation/review")).StatusCode);
        var listed = (await moderator.Http.GetAsync<List<ReportedProfileSummaryDto>>("/api/moderation/review")).Single(r => r.ProfileId == beto.ProfileId);
        Assert.Equal((1, false), (listed.PendingCount, listed.IsBanned));

        var detail = await moderator.Http.GetAsync<ReportedProfileDetailDto>($"/api/moderation/review/{beto.ProfileId}");
        (await moderator.Http.PostAsync($"/api/moderation/review/reports/{detail.Reports.Single().Id}/mark-reviewed", null)).EnsureSuccessStatusCode();
        (await moderator.Http.PostAsync($"/api/moderation/review/{beto.ProfileId}/ban", null)).EnsureSuccessStatusCode();

        // O token que Beto já tinha para de valer na hora, sem esperar expirar.
        Assert.Equal(HttpStatusCode.Unauthorized, (await beto.Http.GetAsync("/api/profile/me")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await LoginAsync(beto)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.Http.GetAsync($"/api/players/{beto.ProfileId}")).StatusCode);
        Assert.DoesNotContain((await SearchCentroOesteAsync(ana)).Items, p => p.Id == beto.ProfileId);
        Assert.DoesNotContain((await ana.Http.GetAsync<PagedResultDto<PostSummaryDto>>("/api/feed?page=1&pageSize=50")).Items, p => p.Id == betoPost.Id);
        var reviewed = (await moderator.Http.GetAsync<List<ReportedProfileSummaryDto>>("/api/moderation/review")).Single(r => r.ProfileId == beto.ProfileId);
        Assert.Equal((0, true), (reviewed.PendingCount, reviewed.IsBanned));

        (await moderator.Http.PostAsync($"/api/moderation/review/{beto.ProfileId}/unban", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(beto)).StatusCode);
    }

    private Task<HttpResponseMessage> LoginAsync(TestPlayer player) => TestPlayer.LoginAsync(factory, player.Auth.Email);

    private static Task<PagedResultDto<PlayerSummaryDto>> SearchCentroOesteAsync(TestPlayer player) =>
        player.Http.GetAsync<PagedResultDto<PlayerSummaryDto>>($"/api/players?region={(int)Region.CentroOeste}");

    private static async Task<PostSummaryDto> PostAsync(TestPlayer player, string content)
    {
        using var form = new MultipartFormDataContent { { new StringContent(content), "content" } };
        return await (await player.Http.PostAsync("/api/feed/posts", form)).ReadAsync<PostSummaryDto>();
    }

    private async Task<HubConnection> ConnectHubAsync(TestPlayer player)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/chat"), options =>
            {
                // O servidor em memória não abre WebSocket de verdade; long polling passa pelo mesmo Hub.
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(player.Auth.Token);
            })
            .Build();
        await connection.StartAsync();
        return connection;
    }
}
