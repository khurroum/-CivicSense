
using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface;

public interface ICommunityEngagementService
{
    Task<CommunityEngagementDto?> GetAsync(
        int issueId,
        int actorId,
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
}
