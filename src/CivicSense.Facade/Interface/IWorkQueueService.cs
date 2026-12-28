using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface
{
    public interface IWorkQueueService
    {
        // Private issues: open service requests of these providers.
        // One provider's jobs are returned in serial order.
        Task<List<QueuePlaceDto>> GetProviderQueuesAsync(
            params int[] providerIds);

        // Public issues: open assignments of these staff members.
        Task<List<QueuePlaceDto>> GetStaffQueuesAsync(
            params int[] staffIds);

        // The places of all issues reported by this person,
        // public and private, by issue ID.
        Task<Dictionary<int, QueuePlaceDto>> GetIssuePlacesAsync(
            int reporterId);
    }
}
