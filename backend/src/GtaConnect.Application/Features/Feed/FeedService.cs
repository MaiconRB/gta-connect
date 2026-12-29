using GtaConnect.Application.Common;
using GtaConnect.Application.Common.Interfaces;
using GtaConnect.Application.Features.Notifications;
using GtaConnect.Application.Resources;
using GtaConnect.Domain.Common.Exceptions;
using GtaConnect.Domain.Entities;
using GtaConnect.Domain.Enums;
using Microsoft.Extensions.Localization;

namespace GtaConnect.Application.Features.Feed;

public class FeedService : IFeedService
{
    private const long MaxPhotoSizeBytes = 2 * 1024 * 1024;
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;

    private readonly IFeedRepository _feedRepository;
    private readonly IPlayerProfileRepository _playerProfileRepository;
    private readonly IPhotoStorageService _photoStorageService;
    private readonly IBlockRepository _blockRepository;
    private readonly IConnectionRepository _connectionRepository;
    private readonly INotificationService _notificationService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public FeedService(
        IFeedRepository feedRepository,
        IPlayerProfileRepository playerProfileRepository,
        IPhotoStorageService photoStorageService,
        IBlockRepository blockRepository,
        IConnectionRepository connectionRepository,
        INotificationService notificationService,
        IStringLocalizer<SharedResource> localizer)
    {
        _feedRepository = feedRepository;
        _playerProfileRepository = playerProfileRepository;
        _photoStorageService = photoStorageService;
        _blockRepository = blockRepository;
        _connectionRepository = connectionRepository;
        _notificationService = notificationService;
        _localizer = localizer;
    }

    public async Task<PostSummaryDto> CreatePostAsync(
        Guid userId,
        string? content,
        Stream? photoContent,
        string? photoFileName,
        long photoContentLength,
        CancellationToken cancellationToken = default)
    {
        // Checagem "não pode estar tudo vazio" acontece AQUI, antes de chamar o domínio —
        // Post.Create também valida isso (defesa em profundidade), mas ArgumentException
        // não é mapeada pelo GlobalExceptionHandler (viraria 500), e postar vazio é um erro
        // de usuário genuinamente alcançável, não um "nunca deveria acontecer".
        if (string.IsNullOrWhiteSpace(content) && photoContent is null)
        {
            throw new ValidationAppException("post", _localizer["Feed_PostEmpty"]);
        }

        string? photoPath = null;
        if (photoContent is not null)
        {
            if (photoContentLength > MaxPhotoSizeBytes)
            {
                throw new ValidationAppException("photo", _localizer["Feed_PhotoTooLarge"]);
            }

            var extension = await ImageSignature.DetectExtensionAsync(photoContent, cancellationToken)
                ?? throw new ValidationAppException("photo", _localizer["Feed_PhotoInvalidType"]);

            photoPath = await _photoStorageService.SavePostPhotoAsync(photoContent, $"post{extension}", cancellationToken);
        }

        var author = await GetProfileOrThrowAsync(userId, cancellationToken);
        var post = Post.Create(author.Id, content, photoPath);
        await _feedRepository.AddPostAsync(post, cancellationToken);

        return new PostSummaryDto(post.Id, author.Id, author.DisplayName, author.AvatarPath, post.Content, post.PhotoPath, post.CreatedAtUtc, 0, false);
    }

    public async Task<PagedResultDto<PostSummaryDto>> GetFeedAsync(Guid userId, int page, int pageSize, bool onlyConnections, CancellationToken cancellationToken = default)
    {
        var profile = await GetProfileOrThrowAsync(userId, cancellationToken);

        var clampedPage = page < 1 ? 1 : page;
        var clampedPageSize = pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);

        // Posts de quem bloqueei (ou que me bloqueou) somem do feed — mesma consistência
        // já aplicada na busca de jogadores e na lista de conversas.
        var blockedOrBlockingIds = await _blockRepository.GetBlockedOrBlockingProfileIdsAsync(profile.Id, cancellationToken);

        // Filtro "só conexões" reaproveita Connection (Reputation) em vez de um sistema de
        // "seguir" separado — Accepted é o único status que conta como "estou conectado".
        IReadOnlyCollection<Guid>? onlyProfileIds = null;
        if (onlyConnections)
        {
            var connections = await _connectionRepository.GetConnectionsForProfileAsync(profile.Id, cancellationToken);
            onlyProfileIds = connections.Where(c => c.Status == ConnectionStatus.Accepted).Select(c => c.OtherProfileId).ToList();
        }

        var (items, totalCount) = await _feedRepository.GetFeedAsync(blockedOrBlockingIds, onlyProfileIds, profile.Id, clampedPage, clampedPageSize, cancellationToken);

        return new PagedResultDto<PostSummaryDto>(items, totalCount, clampedPage, clampedPageSize);
    }

    public async Task DeletePostAsync(Guid userId, Guid postId, CancellationToken cancellationToken = default)
    {
        var profile = await GetProfileOrThrowAsync(userId, cancellationToken);
        var post = await _feedRepository.GetPostByIdAsync(postId, cancellationToken);

        // "Não existe" cobre tanto post inexistente quanto post de outra pessoa — não
        // confirma pra quem pergunta se um post alheio existe (mesmo padrão já usado em
        // conversas/perfis).
        if (post is null || post.AuthorProfileId != profile.Id)
        {
            throw new NotFoundException(nameof(Post), postId);
        }

        await DeletePostAndPhotoAsync(post, cancellationToken);
    }

    public async Task DeletePostAsModeratorAsync(Guid postId, CancellationToken cancellationToken = default)
    {
        var post = await _feedRepository.GetPostByIdAsync(postId, cancellationToken)
            ?? throw new NotFoundException(nameof(Post), postId);

        await DeletePostAndPhotoAsync(post, cancellationToken);
    }

    private async Task DeletePostAndPhotoAsync(Post post, CancellationToken cancellationToken)
    {
        await _feedRepository.DeletePostAsync(post, cancellationToken);

        if (post.PhotoPath is not null)
        {
            await _photoStorageService.DeleteAsync(post.PhotoPath, cancellationToken);
        }
    }

    public async Task<LikeToggleResultDto> ToggleLikeAsync(Guid userId, Guid postId, CancellationToken cancellationToken = default)
    {
        var profile = await GetProfileOrThrowAsync(userId, cancellationToken);

        var post = await _feedRepository.GetPostByIdAsync(postId, cancellationToken)
            ?? throw new NotFoundException(nameof(Post), postId);

        var existingLike = await _feedRepository.FindLikeAsync(post.Id, profile.Id, cancellationToken);

        if (existingLike is null)
        {
            await _feedRepository.AddLikeAsync(PostLike.Create(post.Id, profile.Id), cancellationToken);
            await _notificationService.NotifyAsync(post.AuthorProfileId, profile.Id, NotificationType.PostLiked, post.Id, cancellationToken);
        }
        else
        {
            await _feedRepository.RemoveLikeAsync(existingLike, cancellationToken);
        }

        var likeCount = await _feedRepository.GetLikeCountAsync(post.Id, cancellationToken);
        return new LikeToggleResultDto(existingLike is null, likeCount);
    }

    private async Task<PlayerProfile> GetProfileOrThrowAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await _playerProfileRepository.GetByUserIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(PlayerProfile), userId);
    }
}
