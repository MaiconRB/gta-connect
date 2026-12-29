using System.Threading.Channels;
using GtaConnect.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GtaConnect.Infrastructure.Email;

/// <summary>
/// Enfileira o e-mail e devolve na hora; EmailSenderWorker envia em segundo plano. Assim um SMTP
/// lento não segura o cadastro, e o tempo de resposta de "esqueci a senha" não revela se a conta existe.
/// A fila vive em memória: o que estiver nela se perde num restart, e a pessoa pede o reenvio.
/// </summary>
public class QueuedEmailService : IEmailService
{
    private readonly Channel<QueuedEmail> _queue = Channel.CreateBounded<QueuedEmail>(1000);

    public ChannelReader<QueuedEmail> Reader => _queue.Reader;

    public Task SendEmailAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default) =>
        _queue.Writer.WriteAsync(new QueuedEmail(to, subject, htmlBody), cancellationToken).AsTask();
}

public record QueuedEmail(string To, string Subject, string HtmlBody);

public class EmailSenderWorker : BackgroundService
{
    private readonly QueuedEmailService _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailSenderWorker> _logger;

    public EmailSenderWorker(QueuedEmailService queue, IServiceScopeFactory scopeFactory, ILogger<EmailSenderWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<SmtpEmailService>()
                    .SendEmailAsync(email.To, email.Subject, email.HtmlBody, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                // Sem o destinatário no log: é dado pessoal.
                _logger.LogError(exception, "Falha ao enviar e-mail \"{Subject}\"", email.Subject);
            }
        }
    }
}
