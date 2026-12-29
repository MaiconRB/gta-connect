using System.Collections.Concurrent;
using GtaConnect.Application.Common.Interfaces;
using GtaConnect.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace GtaConnect.Integration.Tests;

/// <summary>
/// Sobe a API inteira em memória contra um PostgreSQL real e descartável (Testcontainers).
/// Só o envio de e-mail é trocado. Precisa do Docker rodando.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ModeratorEmail = "moderador@teste.local";

    /// <summary>Também está na lista de moderadores, mas nenhum teste confirma este e-mail.</summary>
    public const string UnconfirmedModeratorEmail = "moderador-sem-confirmar@teste.local";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly string _webRoot = Directory.CreateTempSubdirectory("gtaconnect-tests-").FullName;

    public RecordingEmailService Emails { get; } = new();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        Directory.Delete(_webRoot, recursive: true);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseWebRoot(_webRoot);
        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgres.GetConnectionString());
        builder.UseSetting("Jwt:SecretKey", "chave-usada-somente-nos-testes-de-integracao");
        builder.UseSetting("Email:SmtpHost", "nao-usado");
        builder.UseSetting("Email:FromEmail", "teste@teste.local");
        builder.UseSetting("FrontendUrl", "http://app.teste");
        builder.UseSetting("ModeratorEmails:0", ModeratorEmail);
        builder.UseSetting("ModeratorEmails:1", UnconfirmedModeratorEmail);
        // Todos os testes saem do mesmo "IP"; o limite de verdade tem um teste próprio.
        builder.UseSetting("RateLimiting:AuthPerMinute", "100000");
        builder.UseSetting("RateLimiting:EmailPerQuarterHour", "100000");
        builder.UseSetting("RateLimiting:GeneralPerMinute", "100000");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(Emails);
        });
    }
}

public class RecordingEmailService : IEmailService
{
    private readonly ConcurrentDictionary<string, string> _lastBodyByRecipient = new();

    public Task SendEmailAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        _lastBodyByRecipient[to] = htmlBody;
        return Task.CompletedTask;
    }

    public string LastBodyTo(string recipient) => _lastBodyByRecipient[recipient];
}

// Um contêiner só para todas as classes. O banco é compartilhado: cada teste cria os
// próprios jogadores e não pode supor que está sozinho nas tabelas.
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
