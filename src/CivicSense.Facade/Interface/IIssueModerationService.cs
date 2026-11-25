using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface
{
    public interface IIssueModerationService
    {
        Task<List<IssueModerationQueueItemDto>> GetPendingAsync(
            int actorId);

        Task<List<MyIssueModerationDto>> GetMineAsync(
            int actorId);

        Task ApproveAsync(
            int issueId,
            int actorId,
            string rowVersion);

        Task RejectAsync(
            int issueId,
            int actorId,
            string rowVersion,
            string reason);
    }
}