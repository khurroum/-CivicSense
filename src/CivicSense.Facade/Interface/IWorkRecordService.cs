using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface
{
    // Who did which work, for the administrator.
    public interface IWorkRecordService
    {
        Task<List<WorkPersonDto>> GetStaffAsync();
        Task<List<WorkPersonDto>> GetProvidersAsync();
    }
}
