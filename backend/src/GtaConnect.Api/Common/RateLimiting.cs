using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using GtaConnect.Application.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace GtaConnect.Api.Common;

/// <summary>
/// Limites por minuto, configuráveis em "RateLimiting". A contagem fica na memória do processo:
/// com mais de uma instância da API, cada uma conta a sua parte.
/// </summary>
public static class RateLimiting
{
    /// <summary>Rotas que recebem senha ou criam conta. Por IP.</summary>
    public const string AuthPolicy = "auth";

    /// <summary>Rotas que disparam e-mail. Por IP.</summary>
    public const string EmailPolicy = "email";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting");
        var authPerMinute = section.GetValue("AuthPerMinute", 10);
        var emailPerQuarterHour = section.GetValue("EmailPerQuarterHour", 5);
        var generalPerMinute = section.GetValue("GeneralPerMinute", 300);

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteProblemAsync;

            options.AddPolicy(AuthPolicy, context => FixedWindow(ClientIp(context), authPerMinute, TimeSpan.FromMinutes(1)));
            options.AddPolicy(EmailPolicy, context => FixedWindow(ClientIp(context), emailPerQuarterHour, TimeSpan.FromMinutes(15)));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                FixedWindow(context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ClientIp(context), generalPerMinute, TimeSpan.FromMinutes(1)));
        });
    }

    private static string ClientIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";

    private static RateLimitPartition<string> FixedWindow(string key, int permits, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window });

    private static async ValueTask WriteProblemAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            httpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var localizer = httpContext.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();
        await httpContext.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = localizer["TooManyRequests_Title"],
            },
        });
    }
}
