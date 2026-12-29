using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using GtaConnect.Application.Features.Auth;
using GtaConnect.Application.Features.Profile;
using GtaConnect.Application.Features.Reputation;
using GtaConnect.Domain.Enums;

namespace GtaConnect.Integration.Tests;

/// <summary>Jogador já cadastrado, com um HttpClient autenticado como ele.</summary>
public class TestPlayer
{
    public const string Password = "Senha123";

    public required HttpClient Http { get; init; }

    public required Guid ProfileId { get; init; }

    public required AuthResponseDto Auth { get; init; }

    public static async Task<TestPlayer> RegisterAsync(ApiFactory factory, string? email = null)
    {
        var http = factory.CreateClient();
        var unique = Guid.NewGuid().ToString("N")[..12];

        var response = await http.PostAsJsonAsync("/api/auth/register", new RegisterRequestDto(
            email ?? $"{unique}@teste.local", Password, $"Jogador {unique}", Platform.Ps5, GameTitle.GtaV));
        var auth = await response.ReadAsync<AuthResponseDto>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        var profile = await http.GetAsync<ProfileResponseDto>("/api/profile/me");
        return new TestPlayer { Http = http, ProfileId = profile.Id, Auth = auth };
    }

    /// <summary>Moderador só existe depois de confirmar o e-mail da lista e entrar de novo.</summary>
    public static async Task<TestPlayer> RegisterModeratorAsync(ApiFactory factory)
    {
        var player = await RegisterAsync(factory, ApiFactory.ModeratorEmail);
        await player.ConfirmEmailAsync(factory);

        var auth = await (await LoginAsync(factory, ApiFactory.ModeratorEmail)).ReadAsync<AuthResponseDto>();
        player.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return new TestPlayer { Http = player.Http, ProfileId = player.ProfileId, Auth = auth };
    }

    public static Task<HttpResponseMessage> LoginAsync(ApiFactory factory, string email, string password = Password) =>
        factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequestDto(email, password));

    public async Task ConfirmEmailAsync(ApiFactory factory)
    {
        var query = Regex.Match(factory.Emails.LastBodyTo(Auth.Email), "confirmar-email(\\?[^\"]+)\"").Groups[1].Value;
        (await factory.CreateClient().GetAsync($"/api/auth/confirm-email{query}")).EnsureSuccessStatusCode();
    }

    public async Task SetProfileAsync(Region? region, PlaystyleTag playstyle = PlaystyleTag.None, AvailabilityTag availability = AvailabilityTag.None)
    {
        var response = await Http.PutAsJsonAsync("/api/profile/me", new UpdateProfileRequestDto("bio", playstyle, 10, null, region, availability));
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> RequestConnectionAsync(TestPlayer other)
    {
        var response = await Http.PostAsJsonAsync("/api/connections", new ConnectionRequestDto(other.ProfileId));
        return (await response.ReadAsync<ConnectionSummaryDto>()).ConnectionId;
    }

    public async Task<Guid> ConnectWithAsync(TestPlayer other)
    {
        var connectionId = await RequestConnectionAsync(other);
        (await other.Http.PostAsync($"/api/connections/{connectionId}/accept", null)).EnsureSuccessStatusCode();
        return connectionId;
    }

    public async Task<Guid> LogSessionAsync(Guid connectionId)
    {
        var response = await Http.PostAsJsonAsync("/api/game-sessions", new LogGameSessionRequestDto(connectionId));
        return await response.ReadAsync<Guid>();
    }

    public async Task RateAsync(Guid sessionId, int score, bool completed = true)
    {
        var response = await Http.PostAsJsonAsync("/api/ratings", new RatingRequestDto(sessionId, score, null, completed, true, false));
        response.EnsureSuccessStatusCode();
    }
}

public static class HttpExtensions
{
    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        // Mostra o corpo do erro na falha do teste, em vez de só o código HTTP.
        if (!response.IsSuccessStatusCode)
        {
            Assert.Fail($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    public static async Task<T> GetAsync<T>(this HttpClient http, string url) => await (await http.GetAsync(url)).ReadAsync<T>();
}
