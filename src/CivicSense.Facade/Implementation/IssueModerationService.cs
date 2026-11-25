using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    public class IssueModerationService
        : IIssueModerationService
    {
        private readonly ApplicationDbContext _context;
        private readonly IPermissionService _permissions;

        public IssueModerationService(
            ApplicationDbContext context,
            IPermissionService permissions)
        {
            _context = context;
            _permissions = permissions;
        }

        private async Task RequireModeratorAsync(int actorId)
        {
            bool isAdmin = await _context.Users
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == actorId &&
                    x.IsActive &&
                    x.Role == UserRoleLookup.Admin);

            if (!isAdmin)
            {
                throw new UnauthorizedAccessException(
                    "Administrator access is required.");
            }

            await _permissions.RequireAsync(
                actorId,
                PermissionCodes.ModerateIssues);
        }

        // ============================================
        // ADMIN: PENDING SUBMISSIONS
        // ============================================

        public async Task<List<IssueModerationQueueItemDto>>
            GetPendingAsync(int actorId)
        {
            await RequireModeratorAsync(actorId);

            var issues = await _context.Issues
                .AsNoTracking()
                .Where(x =>
                    x.IssueType == IssueTypeLookup.PublicCivic &&
                    x.ModerationStatus ==
                        IssueModerationStatusLookup.Pending &&
                    x.Status == IssueStatusLookup.Reported &&
                    !x.IsArchived)
                .OrderBy(x => x.CreatedAt)
                .Select(x => new
                {
                    x.Id,
                    x.Title,
                    x.Description,
                    x.Address,
                    CategoryName = x.Category.Name,
                    ReporterName = x.Reporter.FullName,
                    x.CreatedAt,
                    x.RowVersion
                })
                .ToListAsync();

            return issues.Select(x =>
                new IssueModerationQueueItemDto
                {
                    IssueId = x.Id,
                    Title = x.Title,
                    Description = x.Description,
                    Address = x.Address,
                    CategoryName = x.CategoryName,
                    ReporterName = x.ReporterName,
                    SubmittedAt = x.CreatedAt,
                    RowVersion =
                        Convert.ToBase64String(x.RowVersion)
                }).ToList();
        }

        // ============================================
        // RESIDENT: MY SUBMISSION STATUS
        // ============================================

        public async Task<List<MyIssueModerationDto>>
            GetMineAsync(int actorId)
        {
            bool isActive = await _context.Users
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == actorId &&
                    x.IsActive);

            if (!isActive)
            {
                throw new UnauthorizedAccessException(
                    "An active account is required.");
            }

            var issues = await _context.Issues
                .AsNoTracking()
                .Where(x =>
                    x.ReporterId == actorId &&
                    x.IssueType == IssueTypeLookup.PublicCivic &&
                    !x.IsArchived)
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new
                {
                    x.Id,
                    x.Title,
                    x.ModerationStatus,
                    x.ModerationReason,
                    x.CreatedAt
                })
                .ToListAsync();

            return issues.Select(x =>
                new MyIssueModerationDto
                {
                    IssueId = x.Id,
                    Title = x.Title,
                    Status = x.ModerationStatus,
                    StatusName =
                        IssueModerationStatusLookup.NameOf(
                            x.ModerationStatus),
                    RejectionReason = x.ModerationStatus ==
                        IssueModerationStatusLookup.Rejected
                        ? x.ModerationReason
                        : null,
                    SubmittedAt = x.CreatedAt
                }).ToList();
        }

        // ============================================
        // ADMIN: APPROVE SUBMISSION
        // ============================================

        public Task ApproveAsync(
            int issueId,
            int actorId,
            string rowVersion)
        {
            return DecideAsync(
                issueId,
                actorId,
                rowVersion,
                approved: true,
                reason: null);
        }

        // ============================================
        // ADMIN: REJECT SUBMISSION
        // ============================================

        public Task RejectAsync(
            int issueId,
            int actorId,
            string rowVersion,
            string reason)
        {
            return DecideAsync(
                issueId,
                actorId,
                rowVersion,
                approved: false,
                reason: reason);
        }

        private async Task DecideAsync(
            int issueId,
            int actorId,
            string rowVersion,
            bool approved,
            string? reason)
        {
            await RequireModeratorAsync(actorId);

            if (!approved)
            {
                reason = reason?.Trim();

                if (string.IsNullOrWhiteSpace(reason))
                {
                    throw new ValidationException(
                        "A rejection reason is required.");
                }

                if (reason.Length > 1000)
                {
                    throw new ValidationException(
                        "The rejection reason cannot exceed " +
                        "1000 characters.");
                }
            }

            if (string.IsNullOrWhiteSpace(rowVersion))
            {
                throw new ValidationException(
                    "Missing issue version.");
            }

            byte[] submittedVersion;

            try
            {
                submittedVersion =
                    Convert.FromBase64String(rowVersion);
            }
            catch (FormatException)
            {
                throw new ValidationException(
                    "Invalid issue version.");
            }

            if (submittedVersion.Length != 8)
            {
                throw new ValidationException(
                    "Invalid issue version length.");
            }

            var issue = await _context.Issues
                .SingleOrDefaultAsync(x => x.Id == issueId);

            if (issue == null ||
                issue.IsArchived ||
                issue.IssueType != IssueTypeLookup.PublicCivic)
            {
                throw new KeyNotFoundException(
                    "Public civic issue not found.");
            }

            if (issue.ModerationStatus !=
                    IssueModerationStatusLookup.Pending ||
                issue.Status != IssueStatusLookup.Reported)
            {
                throw new ValidationException(
                    "Only pending submissions can be moderated.");
            }

            if (!issue.RowVersion.SequenceEqual(
                submittedVersion))
            {
                throw new DbUpdateConcurrencyException(
                    "The submission has changed. " +
                    "Reload the approval queue.");
            }

            // Preserve optimistic concurrency protection.
            _context.Entry(issue)
                .Property(x => x.RowVersion)
                .OriginalValue = submittedVersion;

            byte previousStatus = issue.ModerationStatus;

            byte nextStatus = approved
                ? IssueModerationStatusLookup.Approved
                : IssueModerationStatusLookup.Rejected;

            DateTime now = DateTime.UtcNow;

            issue.ModerationStatus = nextStatus;
            issue.ModerationReason =
                approved ? null : reason;
            issue.ModeratedById = actorId;
            issue.ModeratedAt = now;
            issue.UpdatedAt = now;

            _context.Set<IssueModerationAudit>().Add(
                new IssueModerationAudit
                {
                    IssueId = issue.Id,
                    OldStatus = previousStatus,
                    NewStatus = nextStatus,
                    ChangedById = actorId,
                    Note = approved
                        ? "Submission approved."
                        : reason,
                    ChangedAt = now
                });

            _context.Notifications.Add(
                new Notification
                {
                    UserId = issue.ReporterId,
                    IssueId = issue.Id,
                    Title = approved
                        ? "Issue submission approved"
                        : "Issue submission rejected",
                    Message = approved
                        ? "Your issue has been approved " +
                          "and sent to the review queue."
                        : "Your issue was rejected. Reason: " +
                          reason,
                    NotificationType = "IssueModeration",
                    IsRead = false,
                    CreatedAt = now
                });

            // Issue decision, audit and notification
            // are committed atomically by EF Core.
            await _context.SaveChangesAsync();
        }
    }
}