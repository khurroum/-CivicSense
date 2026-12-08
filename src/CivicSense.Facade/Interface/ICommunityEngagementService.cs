
using System.Threading;
using System.Threading.Tasks;
using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface;

public interface ICommunityEngagementService
{
    Task<CommunityEngagementDto?> GetAsync(
        int issueId,
        int actorId,
        CancellationToken cancellationToken = default);

    Task<CommunityEngagementDto?> GetPageAsync(
        int issueId,
        int actorId,
        int page,
        int? focusCommentId = null,
        CancellationToken cancellationToken = default);

    Task SetConfirmationAsync(
        int issueId,
        int actorId,
        bool confirmed,
        CancellationToken cancellationToken = default);

    Task AddPublicCommentAsync(
        int issueId,
        int actorId,
        string? content,
        CancellationToken cancellationToken = default);

    Task AddReplyAsync(
        int issueId,
        int actorId,
        int parentCommentId,
        string? content,
        CancellationToken cancellationToken = default);

    Task EditCommentAsync(
        int issueId,
        int actorId,
        int commentId,
        string? content,
        CancellationToken cancellationToken = default);

    Task DeleteCommentAsync(
        int issueId,
        int actorId,
        int commentId,
        CancellationToken cancellationToken = default);
}
