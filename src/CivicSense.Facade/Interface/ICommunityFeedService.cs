
using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface;

public interface ICommunityFeedService
{
    Task<CommunityFeedDto> GetFeedAsync(
        string? search,
        int? categoryId,
        int page,
        CancellationToken cancellationToken = default);

    Task<CommunityIssueDto?> GetDetailsAsync(
        int issueId,
        CancellationToken cancellationToken = default);
}
