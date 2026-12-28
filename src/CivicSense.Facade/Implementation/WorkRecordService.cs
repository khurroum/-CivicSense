using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    // Reads only what other pages already saved: assignments,
    // service requests, completion checks and ratings.
    public class WorkRecordService : IWorkRecordService
    {
        private readonly ApplicationDbContext _db;

        public WorkRecordService(ApplicationDbContext db)
        {
            _db = db;
        }

        // ==========================================
        // STAFF: PUBLIC ISSUES
        // ==========================================
        public async Task<List<WorkPersonDto>> GetStaffAsync()
        {
            var assignments = await _db.IssueAssignments
                .AsNoTracking()
                .Select(x => new
                {
                    x.Id,
                    x.IssueId,
                    x.StaffId,
                    StaffName = x.Staff.FullName,
                    GivenBy = x.AssignedBy.FullName,
                    x.AssignedAt,
                    x.UnassignedAt,
                    x.IsActive,
                    x.Issue.IssueType,
                    x.Issue.Status,
                    x.Issue.ResolvedAt,
                    x.Issue.Title,
                    x.Issue.IsArchived,
                    Category = x.Issue.Category.Name,
                    Creator = x.Issue.Reporter.FullName
                })
                .ToListAsync();

            var checks = await GetChecksAsync(IssueTypeLookup.PublicCivic);
            var ratings = await GetOldRatingsAsync(
                IssueTypeLookup.PublicCivic);

            var jobs = assignments.Select(x =>
            {
                var own = checks[x.IssueId]
                    .Where(c =>
                        c.CreatedAt >= x.AssignedAt &&
                        (x.IsActive || c.CreatedAt <= x.UnassignedAt))
                    .ToList();

                var job = new WorkJobDto
                {
                    JobId = x.Id,
                    PersonId = x.StaffId,
                    PersonName = x.StaffName,
                    IssueId = x.IssueId,
                    Title = x.Title,
                    Category = x.Category,
                    CreatorName = x.Creator,
                    IsArchived = x.IsArchived,
                    GivenAt = x.AssignedAt,
                    GivenBy = x.GivenBy
                };

                AddReview(job, own,
                    x.IsActive ? ratings.GetValueOrDefault(x.IssueId) : null);

                if (!x.IsActive)
                {
                    SetResult(job, WorkResult.Ended,
                        "Taken back or given to somebody else");
                }
                else if (x.Status == IssueStatusLookup.Resolved)
                {
                    job.FinishedAt = x.ResolvedAt;
                    SetChecked(job, VerificationRules.StateOf(
                        x.IssueType, x.Status,
                        checks[x.IssueId].LastOrDefault()));
                }
                else if (x.Status == IssueStatusLookup.Rejected)
                {
                    SetResult(job, WorkResult.Ended, "Issue rejected");
                }
                else
                {
                    SetOpen(job,
                        x.Status == IssueStatusLookup.InProgress);
                }

                return job;
            }).ToList();

            var workerIds = jobs.Select(x => x.PersonId)
                .Distinct().ToList();

            var people = await _db.Users
                .AsNoTracking()
                .Where(x =>
                    x.Role == UserRoleLookup.Staff ||
                    workerIds.Contains(x.Id))
                .Select(x => new WorkPersonDto
                {
                    Id = x.Id,
                    Name = x.FullName,
                    Email = x.Email,
                    Phone = x.PhoneNumber,
                    IsActive = x.IsActive &&
                        x.Role == UserRoleLookup.Staff
                })
                .ToListAsync();

            return Arrange(people, jobs);
        }

        // ==========================================
        // PROVIDERS: PRIVATE WORK
        // ==========================================
        public async Task<List<WorkPersonDto>> GetProvidersAsync()
        {
            var requests = await _db.ServiceRequests
                .AsNoTracking()
                .Select(x => new
                {
                    x.Id,
                    x.IssueId,
                    x.ServiceProviderId,
                    ProviderName = x.ServiceProvider.BusinessName,
                    x.ServiceProvider.ServiceType,
                    x.Description,
                    x.Status,
                    x.CreatedAt,
                    x.UpdatedAt,
                    Creator = x.User.FullName,
                    Title = x.Issue == null ? null : x.Issue.Title,
                    IsArchived = x.Issue != null && x.Issue.IsArchived
                })
                .ToListAsync();

            var needs = await _db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Select(x => new
                {
                    x.Id,
                    x.IssueId,
                    x.ServiceRequestId,
                    x.ReviewedAt,
                    x.ReviewedById
                })
                .ToDictionaryAsync(x => x.IssueId);

            var reviewerIds = needs.Values
                .Where(x => x.ReviewedById.HasValue)
                .Select(x => x.ReviewedById!.Value)
                .Distinct().ToList();

            var reviewers = await _db.Users
                .AsNoTracking()
                .Where(x => reviewerIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.FullName);

            var checks = await GetChecksAsync(
                IssueTypeLookup.PersonalPrivate);
            var ratings = await GetOldRatingsAsync(
                IssueTypeLookup.PersonalPrivate);

            var jobs = requests.Select(x =>
            {
                var need = x.IssueId.HasValue
                    ? needs.GetValueOrDefault(x.IssueId.Value) : null;

                // The provider who has the issue now.
                bool current =
                    need == null || need.ServiceRequestId == x.Id;

                // The next provider of the same issue starts here.
                DateTime? replacedAt = requests
                    .Where(r =>
                        x.IssueId.HasValue &&
                        r.IssueId == x.IssueId &&
                        r.Id > x.Id)
                    .OrderBy(r => r.Id)
                    .Select(r => (DateTime?)r.CreatedAt)
                    .FirstOrDefault();

                var issueChecks = x.IssueId.HasValue
                    ? checks[x.IssueId.Value].ToList()
                    : new List<IssueVerification>();

                var own = issueChecks
                    .Where(c =>
                        c.CreatedAt >= x.CreatedAt &&
                        (replacedAt == null || c.CreatedAt < replacedAt))
                    .ToList();

                var job = new WorkJobDto
                {
                    JobId = x.Id,
                    PersonId = x.ServiceProviderId,
                    PersonName = x.ProviderName,
                    IssueId = x.IssueId,
                    PrivateNeedId = need?.Id,
                    Title = x.Title ?? x.Description,
                    Category = x.ServiceType,
                    CreatorName = x.Creator,
                    IsArchived = x.IsArchived,

                    // A job moved from another provider was given
                    // when it was moved.
                    GivenAt = current && need?.ReviewedAt > x.CreatedAt
                        ? need.ReviewedAt.Value : x.CreatedAt,
                    GivenBy = current && need?.ReviewedById != null
                        ? reviewers.GetValueOrDefault(
                            need.ReviewedById.Value)
                        : null
                };

                var oldRating = current && x.IssueId.HasValue
                    ? ratings.GetValueOrDefault(x.IssueId.Value) : null;

                AddReview(job, own, oldRating);

                switch (x.Status)
                {
                    case ServiceRequestStatusLookup.Cancelled:
                        SetResult(job, WorkResult.Ended, "Cancelled");
                        break;

                    case ServiceRequestStatusLookup.Rejected:
                        SetResult(job, WorkResult.Ended,
                            "Provider declined");
                        break;

                    case ServiceRequestStatusLookup.Completed
                        when !current:
                        SetResult(job, WorkResult.Ended,
                            "Given to another provider");
                        break;

                    case ServiceRequestStatusLookup.Completed:
                        job.FinishedAt = x.UpdatedAt;

                        // Only issues assigned by an administrator
                        // are checked by the resident.
                        bool confirmed = need == null ||
                            (issueChecks.Count == 0 &&
                             oldRating?.IsResolutionConfirmed == true);

                        SetChecked(job, confirmed
                            ? VerificationState.Completed
                            : VerificationRules.StateOf(
                                true, issueChecks.LastOrDefault()));
                        break;

                    default:
                        SetOpen(job, x.Status ==
                            ServiceRequestStatusLookup.InProgress);
                        break;
                }

                return job;
            }).ToList();

            var workerIds = jobs.Select(x => x.PersonId)
                .Distinct().ToList();

            var providers = await _db.ServiceProviders
                .AsNoTracking()
                .Where(x =>
                    x.IsVerified || workerIds.Contains(x.Id))
                .Select(x => new WorkPersonDto
                {
                    Id = x.Id,
                    Name = x.BusinessName,
                    About = x.ServiceType + ", " + x.ServiceArea,
                    Email = x.User.Email,
                    Phone = x.ContactNumber,
                    IsActive = x.IsActive && x.IsVerified &&
                        x.User.IsActive
                })
                .ToListAsync();

            return Arrange(providers, jobs);
        }

        // ==========================================
        // HELPERS
        // ==========================================

        // Checks of each issue, first round first.
        private async Task<ILookup<int, IssueVerification>>
            GetChecksAsync(byte issueType)
        {
            return (await _db.IssueVerifications
                    .AsNoTracking()
                    .Where(x => x.Issue.IssueType == issueType)
                    .OrderBy(x => x.Round)
                    .ToListAsync())
                .ToLookup(x => x.IssueId);
        }

        // Ratings from the older feedback form.
        private async Task<Dictionary<int, Feedback>>
            GetOldRatingsAsync(byte issueType)
        {
            return (await _db.Feedbacks
                    .AsNoTracking()
                    .Where(x =>
                        x.Issue.IssueType == issueType &&
                        x.UserId == x.Issue.ReporterId)
                    .ToListAsync())
                .GroupBy(x => x.IssueId)
                .ToDictionary(
                    x => x.Key,
                    x => x.OrderByDescending(f => f.CreatedAt).First());
        }

        private static void AddReview(
            WorkJobDto job,
            List<IssueVerification> checks,
            Feedback? oldRating)
        {
            var latest = checks.LastOrDefault();

            job.Rating = latest?.Rating ?? oldRating?.Rating;
            job.Comment = latest == null
                ? oldRating?.Comment : latest.Comment;
            job.TimesSentBack = checks.Count(x =>
                x.AdminDecision == IssueVerification.MoreWorkNeeded);
        }

        private static void SetChecked(
            WorkJobDto job,
            VerificationState state)
        {
            switch (state)
            {
                case VerificationState.Completed:
                    SetResult(job, WorkResult.Complete, "Complete");
                    break;

                case VerificationState.WaitingForAdmin:
                    SetResult(job, WorkResult.NotComplete,
                        "Resident says not complete");
                    break;

                default:
                    SetResult(job, WorkResult.WaitingForCheck,
                        "Waiting for the resident's check");
                    break;
            }
        }

        private static void SetOpen(WorkJobDto job, bool started)
        {
            SetResult(job, WorkResult.NotComplete,
                !started ? "Not started"
                : job.TimesSentBack > 0 ? "Sent back, working again"
                : "Working on it");
        }

        private static void SetResult(
            WorkJobDto job, WorkResult result, string text)
        {
            job.Result = result;
            job.ResultText = text;
        }

        // Most work first.
        private static List<WorkPersonDto> Arrange(
            List<WorkPersonDto> people,
            List<WorkJobDto> jobs)
        {
            var byPerson = jobs.ToLookup(x => x.PersonId);

            foreach (var person in people)
            {
                person.Jobs = byPerson[person.Id]
                    .OrderBy(x => x.GivenAt)
                    .ThenBy(x => x.JobId)
                    .ToList();
            }

            return people
                .OrderByDescending(x => x.Jobs.Count)
                .ThenBy(x => x.Name)
                .ToList();
        }
    }
}
