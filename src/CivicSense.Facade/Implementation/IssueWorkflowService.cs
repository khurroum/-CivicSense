
using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    public class IssueWorkflowService : IIssueWorkflowService
    {
        private readonly ApplicationDbContext _context;
        private readonly IIssueRepository _issues;
        private readonly IUserRepository _users;
        private readonly IIssueAssignmentRepository _assignments;
        private readonly IIssueStatusHistoryRepository _history;
        private readonly INotificationRepository _notifications;

        public IssueWorkflowService(
            ApplicationDbContext context,
            IIssueRepository issues,
            IUserRepository users,
            IIssueAssignmentRepository assignments,
            IIssueStatusHistoryRepository history,
            INotificationRepository notifications,
            DataAccess.Implementation.IssueWorkflowQueryRepository issueWorkflowQueryRepository)
        {
            _context = context;
            _issues = issues;
            _users = users;
            _assignments = assignments;
            _history = history;
            _notifications = notifications;
        }

        // ==========================================
        // ADMIN QUEUE
        // ==========================================
        public async Task<List<WorkflowQueueItemDto>>
            GetAdminQueueAsync(int adminId)
        {
            await FacadeValidation.RequireAdminAsync(
                _users, adminId);

            var issues = await _context.Issues
                .AsNoTracking()
                .Include(x => x.Reporter)
                .Include(x => x.Category)
                .Where(x =>
                    !x.IsArchived &&
                    x.IssueType ==
                        IssueTypeLookup.PublicCivic &&
                    x.ModerationStatus ==
                        IssueModerationStatusLookup.Approved &&
                    (
                        x.Status == IssueStatusLookup.Reported ||
                        x.Status == IssueStatusLookup.UnderReview ||
                        x.Status ==
                            IssueStatusLookup.NeedsInformation ||
                        x.Status == IssueStatusLookup.Reopened ||

                        // The reporter said "not complete" and
                        // an administrator has not decided yet.
                        (
                            x.Status ==
                                IssueStatusLookup.Resolved &&
                            _context.IssueVerifications.Any(v =>
                                v.IssueId == x.Id &&
                                !v.IsComplete &&
                                v.AdminDecision == null)
                        )
                    ))
                .OrderBy(x => x.CreatedAt)
                .ToListAsync();

            var disputedIds = issues
                .Where(x =>
                    x.Status == IssueStatusLookup.Resolved)
                .Select(x => x.Id)
                .ToList();

            var disputes = await _context.IssueVerifications
                .AsNoTracking()
                .Where(v =>
                    disputedIds.Contains(v.IssueId) &&
                    !v.IsComplete &&
                    v.AdminDecision == null)
                .ToDictionaryAsync(v => v.IssueId);

            return issues.Select(x =>
                new WorkflowQueueItemDto
                {
                    Dispute = disputes.TryGetValue(
                        x.Id, out var dispute)
                            ? new VerificationRoundDto
                            {
                                Round = dispute.Round,
                                IsComplete = dispute.IsComplete,
                                Rating = dispute.Rating,
                                Comment = dispute.Comment,
                                PhotoId = dispute.PhotoPath == null
                                    ? null : dispute.Id,
                                CreatedAt = dispute.CreatedAt
                            }
                            : null,

                    IssueId = x.Id,
                    Title = x.Title,
                    CategoryName = x.Category.Name,
                    ReporterName = x.Reporter.FullName,
                    Status = x.Status,
                    Priority = x.Priority,
                    ReportedAt = x.CreatedAt
                }).ToList();
        }

        // ==========================================
        // ACTIVE STAFF OPTIONS
        // ==========================================
        public async Task<List<WorkflowStaffOptionDto>>
            GetActiveStaffAsync(int adminId)
        {
            await FacadeValidation.RequireAdminAsync(
                _users, adminId);

            return await _context.Users
                .AsNoTracking()
                .Where(x =>
                    x.IsActive &&
                    x.Role == UserRoleLookup.Staff)
                .OrderBy(x => x.FullName)
                .Select(x => new WorkflowStaffOptionDto
                {
                    Id = x.Id,
                    FullName = x.FullName
                })
                .ToListAsync();
        }

        // ==========================================
        // STAFF ASSIGNMENTS
        // ==========================================
        public async Task<List<WorkflowAssignmentDto>>
            GetMyAssignmentsAsync(int staffId)
        {
            var staff = await FacadeValidation
                .GetActiveUserAsync(_users, staffId);

            if (staff.Role != UserRoleLookup.Staff)
            {
                throw new UnauthorizedAccessException(
                    "Staff access is required.");
            }

            var assignments = await _context.IssueAssignments
                .AsNoTracking()
                .Include(x => x.Issue)
                    .ThenInclude(x => x.Category)
                .Where(x =>
                    x.StaffId == staffId &&
                    x.IsActive &&
                    !x.Issue.IsArchived &&
                    x.Issue.IssueType ==
                        IssueTypeLookup.PublicCivic &&
                    x.Issue.ModerationStatus ==
                        IssueModerationStatusLookup.Approved)
                .OrderByDescending(x => x.AssignedAt)
                .ToListAsync();

            var issueIds = assignments
                .Select(x => x.IssueId)
                .ToList();

            var latestVerifications =
                (await _context.IssueVerifications
                    .AsNoTracking()
                    .Where(v => issueIds.Contains(v.IssueId))
                    .ToListAsync())
                .GroupBy(v => v.IssueId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(v => v.Round)
                        .First());

            var serials = WorkQueueService.Arrange(assignments
                    .Where(x =>
                        x.Issue.Status ==
                            IssueStatusLookup.Assigned ||
                        x.Issue.Status ==
                            IssueStatusLookup.InProgress)
                    .Select(x => (
                        x.StaffId,
                        x.IssueId,
                        x.Issue.Status ==
                            IssueStatusLookup.InProgress,
                        x.AssignedAt)))
                .ToDictionary(x => x.JobId, x => x.Serial);

            // Open work in serial order, finished work after it.
            return assignments.Select(x =>
                new WorkflowAssignmentDto
                {
                    Serial = serials.TryGetValue(
                        x.IssueId, out int serial)
                            ? serial : null,

                    Verification = VerificationRules.StateOf(
                        x.Issue.IssueType,
                        x.Issue.Status,
                        latestVerifications
                            .GetValueOrDefault(x.IssueId)),

                    // Shown while the extra work is being done.
                    MoreWorkNote =
                        x.Issue.Status ==
                            IssueStatusLookup.Assigned ||
                        x.Issue.Status ==
                            IssueStatusLookup.InProgress
                                ? latestVerifications
                                    .GetValueOrDefault(x.IssueId)
                                    ?.AdminNote
                                : null,
                    AssignmentId = x.Id,
                    IssueId = x.IssueId,
                    Title = x.Issue.Title,
                    Description = x.Issue.Description,
                    Address = x.Issue.Address,
                    CategoryName = x.Issue.Category.Name,
                    Status = x.Issue.Status,
                    Priority = x.Issue.Priority,
                    AssignedAt = x.AssignedAt,
                    ExpectedCompletionAt =
                        x.ExpectedCompletionAt,
                    AssignmentNote = x.AssignmentNote
                })
                .OrderBy(x => x.Serial ?? int.MaxValue)
                .ThenByDescending(x => x.AssignedAt)
                .ToList();
        }

        // ==========================================
        // WORKFLOW HISTORY
        // ==========================================
        public async Task<List<WorkflowHistoryDto>>
            GetHistoryAsync(int issueId, int actorId)
        {
            var actor = await FacadeValidation
                .GetActiveUserAsync(_users, actorId);

            var issue = await _issues.GetByIdAsync(issueId);

            if (issue == null || issue.IsArchived)
            {
                throw new KeyNotFoundException(
                    "Issue not found.");
            }

            bool owner = issue.ReporterId == actor.Id;

            bool admin =
                actor.Role == UserRoleLookup.Admin &&
                issue.IssueType == IssueTypeLookup.PublicCivic;

            bool assignedStaff = false;

            if (actor.Role == UserRoleLookup.Staff &&
                issue.IssueType == IssueTypeLookup.PublicCivic &&
                issue.ModerationStatus ==
                    IssueModerationStatusLookup.Approved)
            {
                var assignment = await _assignments
                    .GetActiveByIssueAsync(issueId);

                assignedStaff =
                    assignment?.StaffId == actor.Id;
            }

            if (!owner && !admin && !assignedStaff)
            {
                throw new UnauthorizedAccessException(
                    "You cannot view this issue history.");
            }

            var history = await _context.IssueStatusHistories
                .AsNoTracking()
                .Include(x => x.ChangedBy)
                .Where(x => x.IssueId == issueId)
                .OrderBy(x => x.ChangedAt)
                .ThenBy(x => x.Id)
                .ToListAsync();

            return history.Select(x =>
                new WorkflowHistoryDto
                {
                    Id = x.Id,
                    IssueId = x.IssueId,
                    OldStatus = x.OldStatus,
                    NewStatus = x.NewStatus,
                    ChangedByName =
                        x.ChangedBy.FullName,
                    Note = x.Note,
                    ChangedAt = x.ChangedAt
                }).ToList();
        }

        // ==========================================
        // ADMIN STARTS NORMAL REVIEW
        // ==========================================
        public async Task ReviewAsync(
            int issueId,
            int adminId)
        {
            await FacadeValidation.RequireAdminAsync(
                _users, adminId);

            var issue = await GetCivicIssueAsync(issueId);

            bool allowed =
                issue.Status == IssueStatusLookup.Reported ||
                issue.Status ==
                    IssueStatusLookup.NeedsInformation ||
                issue.Status == IssueStatusLookup.Reopened;

            if (!allowed)
            {
                throw new ValidationException(
                    "This issue cannot enter review.");
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            await SaveStatusAsync(
                issue,
                IssueStatusLookup.UnderReview,
                adminId,
                "Issue is under review.");

            await AddNotificationAsync(
                issue.ReporterId,
                issue.Id,
                "Issue under review",
                "Your approved civic issue is being reviewed.");

            await transaction.CommitAsync();
        }

        // ==========================================
        // ADMIN ASSIGNS STAFF
        // ==========================================
        public async Task AssignAsync(
            int issueId,
            int staffId,
            int adminId)
        {
            await FacadeValidation.RequireAdminAsync(
                _users, adminId);

            var staff = await FacadeValidation
                .GetActiveUserAsync(_users, staffId);

            if (staff.Role != UserRoleLookup.Staff)
            {
                throw new ValidationException(
                    "Selected account is not Staff.");
            }

            var issue = await GetCivicIssueAsync(issueId);

            if (issue.Status != IssueStatusLookup.UnderReview)
            {
                throw new ValidationException(
                    "Issue must be under review before assignment.");
            }

            var existing = await _assignments
                .GetActiveByIssueAsync(issueId);

            if (existing != null)
            {
                throw new ValidationException(
                    "Issue already has an active assignment.");
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var assignment = new IssueAssignment
            {
                IssueId = issue.Id,
                StaffId = staff.Id,
                AssignedById = adminId,
                AssignedAt = DateTime.UtcNow,
                IsActive = true
            };

            await _assignments.AddAsync(assignment);

            await SaveStatusAsync(
                issue,
                IssueStatusLookup.Assigned,
                adminId,
                "Issue assigned to staff.");

            await AddNotificationAsync(
                staff.Id,
                issue.Id,
                "New issue assigned",
                "A civic issue has been assigned to you.");

            await AddNotificationAsync(
                issue.ReporterId,
                issue.Id,
                "Issue assigned",
                "Your issue has been assigned to staff.");

            await transaction.CommitAsync();
        }

        // ==========================================
        // STAFF STARTS WORK
        // ==========================================
        public async Task StartWorkAsync(
            int issueId,
            int staffId)
        {
            var staff = await FacadeValidation
                .GetActiveUserAsync(_users, staffId);

            if (staff.Role != UserRoleLookup.Staff)
            {
                throw new UnauthorizedAccessException(
                    "Staff access is required.");
            }

            var issue = await GetCivicIssueAsync(issueId);

            await RequireAssignedStaffAsync(issueId, staffId);

            if (issue.Status != IssueStatusLookup.Assigned)
            {
                throw new ValidationException(
                    "Only assigned issues can start work.");
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            await SaveStatusAsync(
                issue,
                IssueStatusLookup.InProgress,
                staffId,
                "Staff started work.");

            await AddNotificationAsync(
                issue.ReporterId,
                issue.Id,
                "Work started",
                "Work has started on your civic issue.");

            await transaction.CommitAsync();
        }

        // ==========================================
        // STAFF RESOLVES ISSUE
        // ==========================================
        public async Task ResolveAsync(
            int issueId,
            int staffId)
        {
            var staff = await FacadeValidation
                .GetActiveUserAsync(_users, staffId);

            if (staff.Role != UserRoleLookup.Staff)
            {
                throw new UnauthorizedAccessException(
                    "Staff access is required.");
            }

            var issue = await GetCivicIssueAsync(issueId);

            await RequireAssignedStaffAsync(issueId, staffId);

            if (issue.Status != IssueStatusLookup.InProgress)
            {
                throw new ValidationException(
                    "Only issues in progress can be resolved.");
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            issue.ResolvedAt = DateTime.UtcNow;

            await SaveStatusAsync(
                issue,
                IssueStatusLookup.Resolved,
                staffId,
                "Issue marked as resolved.");

            await AddNotificationAsync(
                issue.ReporterId,
                issue.Id,
                "Please verify the completed work",
                "Staff marked your issue as resolved. " +
                "Please check the work and tell us " +
                "whether it is complete.",
                NotificationTypes.VerifyCompletion);

            await transaction.CommitAsync();
        }

        // ==========================================
        // ADMIN REJECTS ISSUE DURING REVIEW
        // ==========================================
        public async Task RejectAsync(
            int issueId,
            int adminId,
            string reason)
        {
            await FacadeValidation.RequireAdminAsync(
                _users, adminId);

            if (string.IsNullOrWhiteSpace(reason) ||
                reason.Trim().Length > 1000)
            {
                throw new ValidationException(
                    "A rejection reason of 1 to 1000 characters " +
                    "is required.");
            }

            var issue = await GetCivicIssueAsync(issueId);

            if (issue.Status != IssueStatusLookup.UnderReview)
            {
                throw new ValidationException(
                    "Only issues under review can be rejected.");
            }

            string cleanReason = reason.Trim();

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            await SaveStatusAsync(
                issue,
                IssueStatusLookup.Rejected,
                adminId,
                cleanReason);

            // The rejection reason is provided to the
            // reporter, preserving Step 8.4.1.
            await AddNotificationAsync(
                issue.ReporterId,
                issue.Id,
                "Issue review completed",
                "Your issue was rejected. Reason: " +
                cleanReason);

            await transaction.CommitAsync();
        }

        // ==========================================
        // CENTRAL APPROVAL GATE
        // ==========================================
        private async Task<Issue> GetCivicIssueAsync(int issueId)
        {
            var issue = await _issues.GetByIdAsync(issueId);

            if (issue == null ||
                issue.IsArchived ||
                issue.IssueType != IssueTypeLookup.PublicCivic)
            {
                throw new KeyNotFoundException(
                    "Active public civic issue not found.");
            }

            // Critical: all workflow operations use this.
            if (issue.ModerationStatus !=
                IssueModerationStatusLookup.Approved)
            {
                throw new ValidationException(
                    "This submission has not been approved. " +
                    "It cannot enter the normal issue workflow.");
            }

            return issue;
        }

        // ==========================================
        // VERIFY ASSIGNED STAFF
        // ==========================================
        private async Task RequireAssignedStaffAsync(
            int issueId,
            int staffId)
        {
            var assignment = await _assignments
                .GetActiveByIssueAsync(issueId);

            if (assignment?.StaffId != staffId)
            {
                throw new UnauthorizedAccessException(
                    "This issue is not assigned to you.");
            }
        }

        // ==========================================
        // SAVE STATUS AND HISTORY
        // ==========================================
        private async Task SaveStatusAsync(
            Issue issue,
            byte newStatus,
            int actorId,
            string note)
        {
            byte previousStatus = issue.Status;

            if (previousStatus == newStatus)
            {
                throw new ValidationException(
                    "Issue is already in this status.");
            }

            // Support repositories that return a
            // detached entity.
            var entry = _context.Entry(issue);

            if (entry.State == EntityState.Detached)
            {
                _context.Issues.Attach(issue);
            }

            if (issue.RowVersion == null ||
                issue.RowVersion.Length != 8)
            {
                throw new DbUpdateConcurrencyException(
                    "Invalid issue version. Reload the issue.");
            }

            _context.Entry(issue)
                .Property(x => x.RowVersion)
                .OriginalValue = issue.RowVersion.ToArray();

            issue.Status = newStatus;
            issue.UpdatedAt = DateTime.UtcNow;

            await _issues.UpdateAsync(issue);

            await _history.AddAsync(new IssueStatusHistory
            {
                IssueId = issue.Id,
                OldStatus = previousStatus,
                NewStatus = newStatus,
                ChangedById = actorId,
                Note = note,
                ChangedAt = DateTime.UtcNow
            });
        }

        // ==========================================
        // SEND NOTIFICATION
        // ==========================================
        private async Task AddNotificationAsync(
            int userId,
            int issueId,
            string title,
            string message,
            string type = NotificationTypes.IssueStatus)
        {
            await _notifications.AddAsync(new Notification
            {
                UserId = userId,
                IssueId = issueId,
                Title = title,
                Message = message,
                NotificationType = type,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }
    }
}
