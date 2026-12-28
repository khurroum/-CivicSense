using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    public class IssueVerificationService
        : IIssueVerificationService
    {
        private readonly ApplicationDbContext _context;
        private readonly IUserRepository _users;

        public IssueVerificationService(
            ApplicationDbContext context,
            IUserRepository users)
        {
            _context = context;
            _users = users;
        }

        // ==========================================
        // READ THE VERIFICATION OF ONE ISSUE
        // ==========================================
        public async Task<IssueVerificationDto> GetAsync(
            int issueId,
            int actorId)
        {
            var actor = await FacadeValidation
                .GetActiveUserAsync(_users, actorId);

            var issue = await _context.Issues
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == issueId && !x.IsArchived)
                ?? throw new KeyNotFoundException(
                    "Issue not found.");

            var rounds = await _context.IssueVerifications
                .AsNoTracking()
                .Where(x => x.IssueId == issueId)
                .OrderByDescending(x => x.Round)
                .ToListAsync();

            var work = await GetPrivateWorkAsync(issue);

            var state = await StateOfAsync(
                issue, work, rounds.FirstOrDefault());

            int? needId = await _context.Set<PrivateServiceNeed>()
                .Where(x => x.IssueId == issueId)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync();

            bool owner = issue.ReporterId == actor.Id;
            bool admin = actor.Role == UserRoleLookup.Admin;

            // Comments are for the people working on the issue,
            // not for everyone who can open it.
            bool canRead = owner || admin ||
                await _context.IssueAssignments.AnyAsync(x =>
                    x.IssueId == issueId &&
                    x.StaffId == actor.Id &&
                    x.IsActive) ||
                work?.Request.ServiceProvider.UserId == actor.Id;

            return new IssueVerificationDto
            {
                IssueId = issueId,
                State = state,
                PrivateNeedId = needId,
                NeedsProvider = needId != null && work == null,

                CanVerify = owner &&
                    state == VerificationState.WaitingForReporter,

                CanDecide = admin &&
                    state == VerificationState.WaitingForAdmin,

                Rounds = !canRead
                    ? new List<VerificationRoundDto>()
                    : rounds.Select(x => new VerificationRoundDto
                    {
                        Round = x.Round,
                        IsComplete = x.IsComplete,
                        Rating = x.Rating,
                        Comment = x.Comment,
                        PhotoId = x.PhotoPath == null
                            ? null : x.Id,
                        CreatedAt = x.CreatedAt,
                        AdminDecision = x.AdminDecision,
                        AdminNote = x.AdminNote,
                        DecidedAt = x.DecidedAt
                    }).ToList()
            };
        }

        // ==========================================
        // PICTURE OF ONE REVIEW
        // ==========================================
        public async Task<string?> GetPhotoAsync(
            int verificationId,
            int actorId)
        {
            var photo = await _context.IssueVerifications
                .AsNoTracking()
                .Where(x =>
                    x.Id == verificationId &&
                    x.PhotoPath != null &&
                    !x.Issue.IsArchived)
                .Select(x => new { x.IssueId, x.PhotoPath })
                .FirstOrDefaultAsync();

            if (photo == null)
                return null;

            // The same people who can read the comment.
            var check = await GetAsync(photo.IssueId, actorId);

            return check.Rounds.Any(x => x.PhotoId == verificationId)
                ? photo.PhotoPath
                : null;
        }

        // ==========================================
        // STATES FOR THE "MY ISSUES" PAGE
        // ==========================================
        public async Task<Dictionary<int, VerificationState>>
            GetMyStatesAsync(int reporterId)
        {
            var issues = await _context.Issues
                .AsNoTracking()
                .Where(x =>
                    x.ReporterId == reporterId &&
                    !x.IsArchived &&
                    x.IssueType == IssueTypeLookup.PublicCivic &&
                    x.Status == IssueStatusLookup.Resolved)
                .Select(x => new
                {
                    x.Id,
                    x.IssueType,
                    x.Status,
                    Latest = _context.IssueVerifications
                        .Where(v => v.IssueId == x.Id)
                        .OrderByDescending(v => v.Round)
                        .FirstOrDefault()
                })
                .ToListAsync();

            var states = issues.ToDictionary(
                x => x.Id,
                x => VerificationRules.StateOf(
                    x.IssueType, x.Status, x.Latest));

            // Private issues with completed work.
            var privateIssues = await _context.Issues
                .AsNoTracking()
                .Where(x =>
                    x.ReporterId == reporterId &&
                    !x.IsArchived &&
                    x.IssueType == IssueTypeLookup.PersonalPrivate &&
                    _context.Set<PrivateServiceNeed>().Any(n =>
                        n.IssueId == x.Id &&
                        n.Status == PrivateServiceNeed.Assigned &&
                        _context.ServiceRequests.Any(r =>
                            r.Id == n.ServiceRequestId &&
                            r.Status ==
                                ServiceRequestStatusLookup.Completed)))
                .Select(x => new
                {
                    x.Id,
                    Latest = _context.IssueVerifications
                        .Where(v => v.IssueId == x.Id)
                        .OrderByDescending(v => v.Round)
                        .FirstOrDefault(),
                    Confirmed = _context.Feedbacks.Any(f =>
                        f.IssueId == x.Id &&
                        f.UserId == reporterId &&
                        f.IsResolutionConfirmed)
                })
                .ToListAsync();

            foreach (var x in privateIssues)
            {
                states[x.Id] = x.Latest == null && x.Confirmed
                    ? VerificationState.Completed
                    : VerificationRules.StateOf(true, x.Latest);
            }

            return states;
        }

        // ==========================================
        // THE REPORTER CHECKS THE WORK
        // ==========================================
        public async Task VerifyAsync(
            int issueId,
            int actorId,
            VerifyCompletionDto dto,
            string? photoPath = null)
        {
            ArgumentNullException.ThrowIfNull(dto);
            FacadeValidation.Validate(dto);

            var actor = await FacadeValidation
                .GetActiveUserAsync(_users, actorId);

            var issue = await GetIssueAsync(issueId);

            if (issue.ReporterId != actor.Id)
            {
                throw new UnauthorizedAccessException(
                    "Only the person who reported this issue " +
                    "can verify it.");
            }

            var latest = await GetLatestAsync(issueId);
            var work = await GetPrivateWorkAsync(issue);

            if (await StateOfAsync(issue, work, latest) !=
                VerificationState.WaitingForReporter)
            {
                throw new ValidationException(
                    "This issue is not waiting for " +
                    "your verification.");
            }

            bool complete = dto.IsComplete!.Value;
            string? comment = Clean(dto.Comment);

            if (!complete && comment == null)
            {
                throw new ValidationException(
                    "Please write what is not complete.");
            }

            DateTime now = DateTime.UtcNow;

            var verification = new IssueVerification
            {
                IssueId = issueId,
                Round = (latest?.Round ?? 0) + 1,
                ReporterId = actor.Id,
                IsComplete = complete,
                Rating = dto.Rating,
                Comment = comment,
                PhotoPath = complete ? null : photoPath,
                CreatedAt = now
            };

            _context.IssueVerifications.Add(verification);

            if (complete)
            {
                await AddFeedbackAsync(verification, now);

                await NotifyWorkerAsync(
                    issueId,
                    work,
                    "Work verified as complete",
                    $"The reporter confirmed that issue " +
                    $"#{issueId} is complete. " +
                    $"Rating: {dto.Rating}/5.",
                    now);
            }
            else
            {
                var admins = await _context.Users
                    .AsNoTracking()
                    .Where(x =>
                        x.IsActive &&
                        x.Role == UserRoleLookup.Admin)
                    .Select(x => x.Id)
                    .ToListAsync();

                foreach (int adminId in admins)
                {
                    Notify(
                        adminId,
                        issueId,
                        "Work reported as not complete",
                        $"The reporter says issue #{issueId} " +
                        $"is not complete. " +
                        $"Rating: {dto.Rating}/5. " +
                        $"Comment: {comment}" +
                        (photoPath == null
                            ? string.Empty
                            : " A picture is attached."),
                        NotificationTypes.CompletionDisputed,
                        now);
                }
            }

            // Everything is saved together or not at all.
            await _context.SaveChangesAsync();
        }

        // ==========================================
        // THE ADMINISTRATOR DECIDES
        // ==========================================
        public async Task DecideAsync(
            int issueId,
            int adminId,
            bool confirmComplete,
            string? note)
        {
            await FacadeValidation.RequireAdminAsync(
                _users, adminId);

            var issue = await GetIssueAsync(issueId);
            var latest = await GetLatestAsync(issueId);
            var work = await GetPrivateWorkAsync(issue);

            if (latest == null ||
                await StateOfAsync(issue, work, latest) !=
                    VerificationState.WaitingForAdmin)
            {
                throw new ValidationException(
                    "This issue is not waiting for " +
                    "an administrator decision.");
            }

            string? cleanNote = Clean(note);

            if (cleanNote?.Length >
                IssueVerification.MaxTextLength)
            {
                throw new ValidationException(
                    "The note can have at most 1000 characters.");
            }

            if (!confirmComplete && cleanNote == null)
            {
                throw new ValidationException(
                    "Please write what work is still needed.");
            }

            DateTime now = DateTime.UtcNow;

            latest.AdminDecision = confirmComplete
                ? IssueVerification.ConfirmedComplete
                : IssueVerification.MoreWorkNeeded;

            latest.DecidedById = adminId;
            latest.AdminNote = cleanNote;
            latest.DecidedAt = now;

            if (confirmComplete)
            {
                await AddFeedbackAsync(latest, now);

                string text =
                    $"An administrator checked issue #{issueId} " +
                    "and confirmed that the work is complete." +
                    (cleanNote == null
                        ? string.Empty
                        : " Note: " + cleanNote);

                Notify(
                    issue.ReporterId,
                    issueId,
                    "Issue confirmed as complete",
                    text,
                    NotificationTypes.IssueStatus,
                    now);

                await NotifyWorkerAsync(
                    issueId,
                    work,
                    "Issue confirmed as complete",
                    text,
                    now);
            }
            else if (work != null)
            {
                await SendBackPrivateAsync(
                    issue, work, cleanNote!, now);
            }
            else
            {
                await SendBackAsync(
                    issue, adminId, cleanNote!, now);
            }

            await _context.SaveChangesAsync();
        }

        // ==========================================
        // MORE WORK IS NEEDED
        // ==========================================
        private async Task SendBackAsync(
            Issue issue,
            int adminId,
            string note,
            DateTime now)
        {
            var assignment = await _context.IssueAssignments
                .Include(x => x.Staff)
                .FirstOrDefaultAsync(x =>
                    x.IssueId == issue.Id && x.IsActive);

            bool staffAvailable =
                assignment != null &&
                assignment.Staff.IsActive &&
                assignment.Staff.Role == UserRoleLookup.Staff;

            // The same staff member continues the work. If that
            // person has left, the issue returns to the review
            // queue so that someone else can be assigned.
            byte newStatus = staffAvailable
                ? IssueStatusLookup.InProgress
                : IssueStatusLookup.Reopened;

            if (assignment != null && !staffAvailable)
            {
                assignment.IsActive = false;
                assignment.UnassignedAt = now;
            }

            _context.IssueStatusHistories.Add(
                new IssueStatusHistory
                {
                    IssueId = issue.Id,
                    OldStatus = issue.Status,
                    NewStatus = newStatus,
                    ChangedById = adminId,
                    Note = note,
                    ChangedAt = now
                });

            issue.Status = newStatus;
            issue.ResolvedAt = null;
            issue.UpdatedAt = now;

            if (staffAvailable)
            {
                Notify(
                    assignment!.StaffId,
                    issue.Id,
                    "More work needed",
                    $"Issue #{issue.Id} needs more work. " +
                    "Administrator's note: " + note,
                    NotificationTypes.IssueStatus,
                    now);
            }

            Notify(
                issue.ReporterId,
                issue.Id,
                "More work will be done",
                "An administrator agreed that your issue " +
                "needs more work. You can verify it again " +
                "when the work is finished.",
                NotificationTypes.IssueStatus,
                now);
        }

        private async Task SendBackPrivateAsync(
            Issue issue,
            PrivateWork work,
            string note,
            DateTime now)
        {
            var provider = work.Request.ServiceProvider;

            bool providerAvailable =
                provider.IsActive &&
                provider.IsVerified &&
                provider.User.IsActive &&
                await _context.PermissionGroups.AnyAsync(g =>
                    g.Id == provider.User.CustomRoleId &&
                    g.IsActive &&
                    g.Name == "Service Provider");

            if (providerAvailable)
            {
                // The same provider continues the work.
                work.Request.Status =
                    ServiceRequestStatusLookup.InProgress;
                work.Request.UpdatedAt = now;

                NotifyProvider(
                    work,
                    "More work needed",
                    $"Service request #{work.Request.Id} needs " +
                    "more work. Administrator's note: " + note,
                    now);
            }
            else
            {
                // That provider has left, so an administrator
                // chooses somebody else.
                work.Need.Status = PrivateServiceNeed.Pending;
                work.Need.AssignedProviderId = null;
                work.Need.ServiceRequestId = null;
            }

            Notify(
                issue.ReporterId,
                issue.Id,
                "More work will be done",
                "An administrator agreed that your issue " +
                "needs more work. You can verify it again " +
                "when the work is finished.",
                NotificationTypes.IssueStatus,
                now);
        }

        // ==========================================
        // HELPERS
        // ==========================================
        private async Task<Issue> GetIssueAsync(int issueId)
        {
            return await _context.Issues
                .FirstOrDefaultAsync(x =>
                    x.Id == issueId && !x.IsArchived)
                ?? throw new KeyNotFoundException(
                    "Issue not found.");
        }

        private Task<IssueVerification?> GetLatestAsync(
            int issueId)
        {
            return _context.IssueVerifications
                .Where(x => x.IssueId == issueId)
                .OrderByDescending(x => x.Round)
                .FirstOrDefaultAsync();
        }

        // The provider's work on a private issue.
        private sealed record PrivateWork(
            PrivateServiceNeed Need,
            ServiceRequest Request);

        private async Task<PrivateWork?> GetPrivateWorkAsync(
            Issue issue)
        {
            if (issue.IssueType != IssueTypeLookup.PersonalPrivate)
                return null;

            var need = await _context.Set<PrivateServiceNeed>()
                .FirstOrDefaultAsync(x =>
                    x.IssueId == issue.Id &&
                    x.Status == PrivateServiceNeed.Assigned);

            if (need?.ServiceRequestId == null)
                return null;

            var request = await _context.ServiceRequests
                .Include(x => x.ServiceProvider)
                    .ThenInclude(x => x.User)
                .FirstOrDefaultAsync(x =>
                    x.Id == need.ServiceRequestId);

            return request == null
                ? null
                : new PrivateWork(need, request);
        }

        private async Task<VerificationState> StateOfAsync(
            Issue issue,
            PrivateWork? work,
            IssueVerification? latest)
        {
            if (work == null)
            {
                return VerificationRules.StateOf(
                    issue.IssueType, issue.Status, latest);
            }

            bool finished = work.Request.Status ==
                ServiceRequestStatusLookup.Completed;

            // Confirmed with the old rating form.
            if (finished && latest == null &&
                await _context.Feedbacks.AnyAsync(x =>
                    x.IssueId == issue.Id &&
                    x.UserId == issue.ReporterId &&
                    x.IsResolutionConfirmed))
            {
                return VerificationState.Completed;
            }

            return VerificationRules.StateOf(finished, latest);
        }

        private static string? Clean(string? text)
        {
            return string.IsNullOrWhiteSpace(text)
                ? null
                : text.Trim();
        }

        // The final rating also appears on the existing
        // Feedback pages, so nobody is asked to rate twice.
        private async Task AddFeedbackAsync(
            IssueVerification verification,
            DateTime now)
        {
            bool exists = await _context.Feedbacks
                .AnyAsync(x =>
                    x.IssueId == verification.IssueId &&
                    x.UserId == verification.ReporterId);

            if (exists)
                return;

            _context.Feedbacks.Add(new Feedback
            {
                IssueId = verification.IssueId,
                UserId = verification.ReporterId,
                Rating = verification.Rating,
                Comment = verification.Comment,
                IsResolutionConfirmed = verification.IsComplete,
                CreatedAt = now
            });
        }

        // Tells the staff member or the provider who did the work.
        private async Task NotifyWorkerAsync(
            int issueId,
            PrivateWork? work,
            string title,
            string message,
            DateTime now)
        {
            if (work != null)
            {
                NotifyProvider(work, title, message, now);
                return;
            }

            int? staffId = await _context.IssueAssignments
                .Where(x => x.IssueId == issueId && x.IsActive)
                .Select(x => (int?)x.StaffId)
                .FirstOrDefaultAsync();

            if (staffId.HasValue)
            {
                Notify(
                    staffId.Value, issueId, title, message,
                    NotificationTypes.IssueStatus, now);
            }
        }

        // A provider cannot open the private issue, so this
        // notification leads to the service requests.
        private void NotifyProvider(
            PrivateWork work,
            string title,
            string message,
            DateTime now)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = work.Request.ServiceProvider.UserId,
                IssueId = null,
                Title = title,
                Message = message,
                NotificationType = "ProviderAssignment",
                IsRead = false,
                CreatedAt = now
            });
        }

        private void Notify(
            int userId,
            int issueId,
            string title,
            string message,
            string type,
            DateTime now)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = userId,
                IssueId = issueId,
                Title = title,
                Message = message,
                NotificationType = type,
                IsRead = false,
                CreatedAt = now
            });
        }
    }
}
