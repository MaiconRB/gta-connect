using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using GtaConnect.Application.Features.Auth;
using GtaConnect.Domain.Enums;
using GtaConnect.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GtaConnect.Integration.Tests;

[Collection(ApiCollection.Name)]
public class AuthAndDatabaseTests(ApiFactory factory)
{
    [Fact]
    public void Migrations_CobremOModeloAtual()
    {
        using var scope = factory.Services.CreateScope();
        Assert.False(scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Health_ComBancoNoAr_RespondeOk()
    {
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Login_ComEmailEmOutraCaixa_Funciona()
    {
        var player = await TestPlayer.RegisterAsync(factory);

        var response = await LoginAsync(player.Auth.Email.ToUpperInvariant(), TestPlayer.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_ComSenhaErrada_Retorna400()
    {
        var player = await TestPlayer.RegisterAsync(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await LoginAsync(player.Auth.Email, "Errada123")).StatusCode);
    }

    [Fact]
    public async Task Cadastro_ComEmailRepetidoEmOutraCaixa_Retorna400()
    {
        var player = await TestPlayer.RegisterAsync(factory);

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequestDto(
            player.Auth.Email.ToUpperInvariant(), TestPlayer.Password, "Outro", Platform.Ps5, GameTitle.GtaV));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ConfirmarEmail_ComOLinkEnviado_MarcaComoConfirmado()
    {
        var player = await TestPlayer.RegisterAsync(factory);
        // O reenvio é aguardado pela API; o e-mail do cadastro é disparado sem espera.
        (await player.Http.PostAsync("/api/auth/resend-confirmation", null)).EnsureSuccessStatusCode();
        var query = Regex.Match(factory.Emails.LastBodyTo(player.Auth.Email), "confirmar-email(\\?[^\"]+)\"").Groups[1].Value;

        (await factory.CreateClient().GetAsync($"/api/auth/confirm-email{query}")).EnsureSuccessStatusCode();

        var auth = await (await LoginAsync(player.Auth.Email, TestPlayer.Password)).ReadAsync<AuthResponseDto>();
        Assert.True(auth.EmailConfirmed);
    }

    [Theory]
    [InlineData("/api/profile/me")]
    [InlineData("/api/players")]
    [InlineData("/api/feed")]
    [InlineData("/api/moderation/review")]
    public async Task RotaProtegida_SemToken_Retorna401(string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task SeedDeDesenvolvimento_ForaDeDevelopment_Retorna404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().PostAsync("/api/dev/seed", null)).StatusCode);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequestDto(email, password));
}
