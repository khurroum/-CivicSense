using CivicSense.Entities;
using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface
{
    public interface IIssueVerificationService
    {
        Task<IssueVerificationDto> GetAsync(
            int issueId, int actorId);

        // Verification state of each of the reporter's issues.
        Task<Dictionary<int, VerificationState>>
            GetMyStatesAsync(int reporterId);

        // The reporter says whether the work is complete.
        Task VerifyAsync(
            int issueId, int actorId, VerifyCompletionDto dto,
            string? photoPath = null);

        // Stored file name of a review picture, or null when it
        // does not exist or this person may not see it.
        Task<string?> GetPhotoAsync(
            int verificationId, int actorId);

        // The administrator decides after "not complete".
        Task DecideAsync(
            int issueId, int adminId,
            bool confirmComplete, string? note);
    }
}
