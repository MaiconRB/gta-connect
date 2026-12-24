using System.Net;
using System.Net.Http.Json;
using GtaConnect.Application.Common;
using GtaConnect.Application.Features.Moderation;
using GtaConnect.Application.Features.PlayerSearch;
using GtaConnect.Application.Features.Reputation;
using GtaConnect.Domain.Enums;

namespace GtaConnect.Integration.Tests;

[Collection(ApiCollection.Name)]
public class ReputationAndSearchTests(ApiFactory factory)
{
    [Fact]
    public async Task PedidoDeConexao_DepoisDeRecusado_PodeSerRefeito()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var first = await ana.RequestConnectionAsync(beto);
        (await beto.Http.PostAsync($"/api/connections/{first}/decline", null)).EnsureSuccessStatusCode();

        var second = await ana.RequestConnectionAsync(beto);

        Assert.NotEqual(first, second);
        var status = await ana.Http.GetAsync<ConnectionStatusDto>($"/api/connections/with/{beto.ProfileId}");
        Assert.Equal(ConnectionStatus.Pending, status.Status);
    }

    [Fact]
    public async Task PedidoDeConexao_JaPendente_NaoDuplica()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));

        var first = await ana.RequestConnectionAsync(beto);

        Assert.Equal(first, await ana.RequestConnectionAsync(beto));
        Assert.Equal(first, await beto.RequestConnectionAsync(ana));
    }

    [Fact]
    public async Task Avaliacao_ReenviadaNaMesmaSessao_Substitui_EEmSessaoNova_Soma()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var connection = await ana.ConnectWithAsync(beto);
        var session = await ana.LogSessionAsync(connection);

        await ana.RateAsync(session, 1);
        await ana.RateAsync(session, 5);
        var afterResend = await ana.Http.GetAsync<PlayerSummaryDto>($"/api/players/{beto.ProfileId}");
        await ana.RateAsync(await ana.LogSessionAsync(connection), 2);
        var afterNewSession = await ana.Http.GetAsync<PlayerSummaryDto>($"/api/players/{beto.ProfileId}");

        Assert.Equal((5, 1), (afterResend.AverageRating, afterResend.RatingCount));
        Assert.Equal((3.5, 2), (afterNewSession.AverageRating, afterNewSession.RatingCount));
    }

    [Fact]
    public async Task RegistrarSessao_SemConexaoAceita_Retorna400()
    {
        var (ana, beto) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        var pending = await ana.RequestConnectionAsync(beto);

        var response = await ana.Http.PostAsJsonAsync("/api/game-sessions", new LogGameSessionRequestDto(pending));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Busca_OrdenaPorConfiabilidadeEAfinidade()
    {
        const PlaystyleTag tags = PlaystyleTag.GrindDeHeist | PlaystyleTag.Corrida;
        var searcher = await TestPlayer.RegisterAsync(factory);
        await searcher.SetProfileAsync(Region.Sul, tags);

        // O melhor é criado primeiro: a ordenação antiga era do mais novo para o mais velho,
        // então o teste não passa por acaso.
        var reliable = await TestPlayer.RegisterAsync(factory);
        var similar = await TestPlayer.RegisterAsync(factory);
        var neutral = await TestPlayer.RegisterAsync(factory);
        var quitter = await TestPlayer.RegisterAsync(factory);
        await reliable.SetProfileAsync(Region.Sul);
        await similar.SetProfileAsync(Region.Sul, tags);
        await neutral.SetProfileAsync(Region.Sul);
        await quitter.SetProfileAsync(Region.Sul);
        await searcher.RateAsync(await searcher.LogSessionAsync(await searcher.ConnectWithAsync(reliable)), 5, completed: true);
        await searcher.RateAsync(await searcher.LogSessionAsync(await searcher.ConnectWithAsync(quitter)), 1, completed: false);

        var result = await SearchAsync(searcher, "region=5");

        Assert.Equal(
            [reliable.ProfileId, similar.ProfileId, neutral.ProfileId, quitter.ProfileId],
            result.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task Busca_FiltraPorTags_Pagina_EEscondeBloqueadosDosDoisLados()
    {
        var (ana, beto, caio) = (await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory), await TestPlayer.RegisterAsync(factory));
        await ana.SetProfileAsync(Region.Norte, PlaystyleTag.RolePlay, AvailabilityTag.Noite);
        await beto.SetProfileAsync(Region.Norte, PlaystyleTag.RolePlay | PlaystyleTag.Corrida, AvailabilityTag.Noite);
        await caio.SetProfileAsync(Region.Norte, PlaystyleTag.Corrida, AvailabilityTag.Manha);

        var rolePlay = await SearchAsync(ana, $"region=1&playstyleTags={(int)PlaystyleTag.RolePlay}&availabilityTags={(int)AvailabilityTag.Noite}");
        var firstPage = await SearchAsync(ana, "region=1&page=1&pageSize=1");
        (await ana.Http.PostAsJsonAsync("/api/moderation/blocks", new BlockRequestDto(beto.ProfileId))).EnsureSuccessStatusCode();

        Assert.Equal([beto.ProfileId], rolePlay.Items.Select(p => p.Id));
        Assert.Equal((1, 2), (firstPage.Items.Count, firstPage.TotalCount));
        Assert.Equal([caio.ProfileId], (await SearchAsync(ana, "region=1")).Items.Select(p => p.Id));
        Assert.Equal([caio.ProfileId], (await SearchAsync(beto, "region=1")).Items.Select(p => p.Id));
    }

    private static Task<PagedResultDto<PlayerSummaryDto>> SearchAsync(TestPlayer player, string query) =>
        player.Http.GetAsync<PagedResultDto<PlayerSummaryDto>>($"/api/players?{query}");
}
