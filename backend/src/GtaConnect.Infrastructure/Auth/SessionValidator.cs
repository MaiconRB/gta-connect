using GtaConnect.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GtaConnect.Infrastructure.Auth;

/// <summary>
/// Um JWT sozinho vale até expirar. Esta consulta, feita a cada requisição autenticada, é o que
/// permite derrubar uma sessão na hora: banimento, troca de senha ou conta excluída.
/// </summary>
public class SessionValidator
{
    public const string SecurityStampClaim = "stamp";

    private readonly AppDbContext _dbContext;

    public SessionValidator(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<bool> IsValidAsync(Guid userId, string? securityStamp, CancellationToken cancellationToken = default)
    {
        return _dbContext.Users.AnyAsync(
            u => u.Id == userId
                && u.SecurityStamp == securityStamp
                && !_dbContext.PlayerProfiles.Any(p => p.ApplicationUserId == userId && p.BannedAtUtc != null),
            cancellationToken);
    }
}
