using GtaConnect.Api.Common;
using GtaConnect.Infrastructure.Auth;
using Microsoft.AspNetCore.SignalR;

namespace GtaConnect.Api.Hubs;

/// <summary>
/// Por WebSocket o JWT só é conferido ao abrir a conexão, que pode durar horas. Este filtro repete
/// a conferência a cada chamada, para a troca de senha e o banimento valerem também no chat aberto.
/// </summary>
public class SessionHubFilter : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var user = context.Context.User!;
        var isValid = await context.ServiceProvider.GetRequiredService<SessionValidator>().IsValidAsync(
            user.GetUserId(), user.FindFirst(SessionValidator.SecurityStampClaim)?.Value, context.Context.ConnectionAborted);

        if (!isValid)
        {
            context.Context.Abort();
            throw new HubException("Sua sessão terminou. Entre de novo para continuar.");
        }

        return await next(context);
    }
}
