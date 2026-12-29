using GtaConnect.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GtaConnect.Infrastructure.Persistence.Repositories;

public class AccountDeletionRepository : IAccountDeletionRepository
{
    private readonly AppDbContext _dbContext;

    public AccountDeletionRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // As tabelas do domínio não têm FK entre si, então nada é apagado em cascata: entidade nova
    // ligada a um perfil precisa ganhar uma linha aqui.
    public async Task<IReadOnlyList<string>> DeleteAccountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var profile = await _dbContext.PlayerProfiles.AsNoTracking()
            .SingleAsync(p => p.ApplicationUserId == userId, cancellationToken);
        var id = profile.Id;

        var photoPaths = await _dbContext.Posts
            .Where(p => p.AuthorProfileId == id && p.PhotoPath != null)
            .Select(p => p.PhotoPath!)
            .ToListAsync(cancellationToken);
        if (profile.AvatarPath is not null)
        {
            photoPaths.Add(profile.AvatarPath);
        }

        var myPosts = _dbContext.Posts.Where(p => p.AuthorProfileId == id);
        await _dbContext.PostLikes
            .Where(l => l.ProfileId == id || myPosts.Any(p => p.Id == l.PostId))
            .ExecuteDeleteAsync(cancellationToken);
        await myPosts.ExecuteDeleteAsync(cancellationToken);

        var myConversations = _dbContext.Conversations.Where(c => c.ParticipantAId == id || c.ParticipantBId == id);
        await _dbContext.Messages
            .Where(m => myConversations.Any(c => c.Id == m.ConversationId))
            .ExecuteDeleteAsync(cancellationToken);
        await myConversations.ExecuteDeleteAsync(cancellationToken);

        await _dbContext.Ratings.Where(r => r.RatedProfileId == id).ExecuteDeleteAsync(cancellationToken);
        await _dbContext.Ratings
            .Where(r => r.RaterProfileId == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Comment, (string?)null), cancellationToken);

        var myConnections = _dbContext.Connections.Where(c => c.RequesterProfileId == id || c.AddresseeProfileId == id);
        await _dbContext.GameSessions
            .Where(s => myConnections.Any(c => c.Id == s.ConnectionId))
            .ExecuteDeleteAsync(cancellationToken);
        await myConnections.ExecuteDeleteAsync(cancellationToken);

        await _dbContext.Blocks.Where(b => b.BlockerProfileId == id || b.BlockedProfileId == id).ExecuteDeleteAsync(cancellationToken);
        await _dbContext.Reports.Where(r => r.ReporterProfileId == id || r.ReportedProfileId == id).ExecuteDeleteAsync(cancellationToken);
        await _dbContext.Notifications.Where(n => n.RecipientProfileId == id || n.ActorProfileId == id).ExecuteDeleteAsync(cancellationToken);

        await _dbContext.PlayerProfiles.Where(p => p.Id == id).ExecuteDeleteAsync(cancellationToken);
        // Papéis, claims e tokens do Identity têm FK com cascata para AspNetUsers.
        await _dbContext.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return photoPaths;
    }
}
