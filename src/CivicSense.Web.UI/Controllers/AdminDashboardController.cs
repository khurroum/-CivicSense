
using System.Security.Claims;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminDashboardController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;
        private readonly INotificationService _notifications;

        public AdminDashboardController(
            ApplicationDbContext db,
            IPermissionService permissions,
            INotificationService notifications)
        {
            _db = db;
            _permissions = permissions;
            _notifications = notifications;
        }

        private int CurrentUserId
        {
            get
            {
                if (!int.TryParse(
                    User.FindFirstValue(ClaimTypes.NameIdentifier),
                    out int id) || id <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            int actorId = CurrentUserId;

            var activeAdmin = await _db.Users
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == actorId &&
                    x.IsActive &&
                    x.Role == UserRoleLookup.Admin);

            if (!activeAdmin)
                return Forbid();

            bool canModerate =
                await _permissions.HasPermissionAsync(
                    actorId, PermissionCodes.ModerateIssues);

            bool canManageAccess =
                await _permissions.HasPermissionAsync(
                    actorId, PermissionCodes.ManageAccess);

            bool canManageCategories =
                await _permissions.HasPermissionAsync(
                    actorId, PermissionCodes.ManageCategories);

            var model = new AdminDashboardViewModel
            {
                UserId = actorId,
                FullName =
                    User.FindFirstValue(ClaimTypes.Name)
                    ?? "Administrator",

                CanModerate = canModerate,
                CanManageAccess = canManageAccess,
                CanManageCategories = canManageCategories
            };

            // =======================================
            // PUBLIC CIVIC STATISTICS ONLY
            // =======================================

            var summary = await _db.Issues
                .AsNoTracking()
                .Where(x =>
                    !x.IsArchived &&
                    x.IssueType ==
                        IssueTypeLookup.PublicCivic)
                .GroupBy(x => 1)
                .Select(group => new
                {
                    Total = group.Count(),

                    Pending = group.Count(x =>
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Pending),

                    ReviewQueue = group.Count(x =>
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Approved &&
                        (
                            x.Status == IssueStatusLookup.Reported ||
                            x.Status == IssueStatusLookup.UnderReview ||
                            x.Status ==
                                IssueStatusLookup.NeedsInformation ||
                            x.Status == IssueStatusLookup.Reopened
                        )),

                    UnderReview = group.Count(x =>
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Approved &&
                        x.Status == IssueStatusLookup.UnderReview),

                    Assigned = group.Count(x =>
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Approved &&
                        x.Status == IssueStatusLookup.Assigned),

                    InProgress = group.Count(x =>
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Approved &&
                        x.Status == IssueStatusLookup.InProgress),

                    Resolved = group.Count(x =>
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Approved &&
                        x.Status == IssueStatusLookup.Resolved),

                    Rejected = group.Count(x =>
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Rejected ||
                        (
                            x.ModerationStatus ==
                                IssueModerationStatusLookup.Approved &&
                            x.Status == IssueStatusLookup.Rejected
                        ))
                })
                .FirstOrDefaultAsync();

            if (summary != null)
            {
                model.TotalPublicIssues = summary.Total;

                // A moderator-only statistic.
                if (canModerate)
                    model.PendingApprovals = summary.Pending;

                // Includes work that the reporter
                // reported as not complete.
                model.NormalReviewQueue =
                    summary.ReviewQueue +
                    await _db.IssueVerifications.CountAsync(v =>
                        !v.IsComplete &&
                        v.AdminDecision == null &&
                        !v.Issue.IsArchived &&
                        v.Issue.Status ==
                            IssueStatusLookup.Resolved);

                model.UnderReview = summary.UnderReview;
                model.Assigned = summary.Assigned;
                model.InProgress = summary.InProgress;
                model.Resolved = summary.Resolved;
                model.Rejected = summary.Rejected;
            }

            model.ActiveStaff = await _db.Users
                .AsNoTracking()
                .CountAsync(x =>
                    x.IsActive &&
                    x.Role == UserRoleLookup.Staff);

            if (canManageAccess)
            {
                model.RegisteredUsers =
                    await _db.Users
                        .AsNoTracking()
                        .CountAsync();
            }

            // =======================================
            // PENDING APPROVAL PREVIEW
            // =======================================

            if (canModerate)
            {
                model.PendingItems = await _db.Issues
                    .AsNoTracking()
                    .Where(x =>
                        !x.IsArchived &&
                        x.IssueType ==
                            IssueTypeLookup.PublicCivic &&
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Pending &&
                        x.Status == IssueStatusLookup.Reported)
                    .OrderBy(x => x.CreatedAt)
                    .Take(5)
                    .Select(x => new AdminIssueRowViewModel
                    {
                        IssueId = x.Id,
                        Title = x.Title,
                        CategoryName = x.Category.Name,
                        ReporterName = x.Reporter.FullName,
                        Status = x.Status,
                        Priority = x.Priority,
                        CreatedAt = x.CreatedAt
                    })
                    .ToListAsync();
            }

            // =======================================
            // NORMAL REVIEW QUEUE PREVIEW
            // =======================================

            model.ReviewItems = await _db.Issues
                .AsNoTracking()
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
                        (
                            x.Status ==
                                IssueStatusLookup.Resolved &&
                            _db.IssueVerifications.Any(v =>
                                v.IssueId == x.Id &&
                                !v.IsComplete &&
                                v.AdminDecision == null)
                        )
                    ))
                .OrderBy(x => x.CreatedAt)
                .Take(5)
                .Select(x => new AdminIssueRowViewModel
                {
                    IssueId = x.Id,
                    Title = x.Title,
                    CategoryName = x.Category.Name,
                    ReporterName = x.Reporter.FullName,
                    Status = x.Status,
                    Priority = x.Priority,
                    CreatedAt = x.CreatedAt
                })
                .ToListAsync();

            // =======================================
            // STAFF WORKLOAD
            // =======================================

            model.StaffWorkloads =
                await _db.IssueAssignments
                    .AsNoTracking()
                    .Where(x =>
                        x.IsActive &&
                        x.Staff.IsActive &&
                        x.Staff.Role == UserRoleLookup.Staff &&
                        !x.Issue.IsArchived &&
                        x.Issue.IssueType ==
                            IssueTypeLookup.PublicCivic &&
                        x.Issue.ModerationStatus ==
                            IssueModerationStatusLookup.Approved &&
                        (
                            x.Issue.Status ==
                                IssueStatusLookup.Assigned ||
                            x.Issue.Status ==
                                IssueStatusLookup.InProgress
                        ))
                    .GroupBy(x => new
                    {
                        x.StaffId,
                        x.Staff.FullName
                    })
                    .Select(group =>
                        new AdminStaffWorkloadViewModel
                        {
                            StaffId = group.Key.StaffId,
                            FullName = group.Key.FullName,
                            ActiveAssignments = group.Count(),
                            InProgress = group.Count(x =>
                                x.Issue.Status ==
                                    IssueStatusLookup.InProgress)
                        })
                    .OrderByDescending(x => x.ActiveAssignments)
                    .ThenBy(x => x.FullName)
                    .Take(5)
                    .ToListAsync();

            // =======================================
            // RECENT WORKFLOW ACTIVITY
            // =======================================

            var workflowActivity =
                await _db.IssueStatusHistories
                    .AsNoTracking()
                    .Where(x =>
                        !x.Issue.IsArchived &&
                        x.Issue.IssueType ==
                            IssueTypeLookup.PublicCivic &&
                        x.Issue.ModerationStatus ==
                            IssueModerationStatusLookup.Approved &&
                        x.NewStatus != IssueStatusLookup.Reported)
                    .OrderByDescending(x => x.ChangedAt)
                    .ThenByDescending(x => x.Id)
                    .Take(5)
                    .Select(x => new
                    {
                        x.IssueId,
                        x.Issue.Title,
                        x.NewStatus,
                        x.ChangedAt
                    })
                    .ToListAsync();

            var activity = workflowActivity
                .Select(x => new AdminActivityViewModel
                {
                    IssueId = x.IssueId,
                    IssueTitle = x.Title,
                    Description =
                        "Workflow changed to " +
                        IssueStatusLookup.NameOf(x.NewStatus),
                    OccurredAt = x.ChangedAt,
                    Kind = "Workflow"
                })
                .ToList();

            // Moderation audit details are visible only
            // to authorized submission moderators.
            if (canModerate)
            {
                var moderationActivity =
                    await _db.Set<IssueModerationAudit>()
                        .AsNoTracking()
                        .Where(x =>
                            x.Issue.IssueType ==
                                IssueTypeLookup.PublicCivic &&
                            !x.Issue.IsArchived &&
                            (
                                x.NewStatus ==
                                    IssueModerationStatusLookup.Approved ||
                                x.NewStatus ==
                                    IssueModerationStatusLookup.Rejected
                            ))
                        .OrderByDescending(x => x.ChangedAt)
                        .ThenByDescending(x => x.Id)
                        .Take(5)
                        .Select(x => new
                        {
                            x.IssueId,
                            x.Issue.Title,
                            x.NewStatus,
                            x.ChangedAt
                        })
                        .ToListAsync();

                activity.AddRange(
                    moderationActivity.Select(x =>
                        new AdminActivityViewModel
                        {
                            IssueId = x.IssueId,
                            IssueTitle = x.Title,
                            Description =
                                x.NewStatus ==
                                    IssueModerationStatusLookup.Approved
                                    ? "Submission approved"
                                    : "Submission rejected",
                            OccurredAt = x.ChangedAt,
                            Kind = "Moderation"
                        }));
            }

            model.RecentActivity = activity
                .OrderByDescending(x => x.OccurredAt)
                .Take(5)
                .ToList();

            // =======================================
            // SIX-MONTH CIVIC SUBMISSION TREND
            // =======================================

            DateTime now = DateTime.UtcNow;

            DateTime firstMonth = new DateTime(
                now.Year,
                now.Month,
                1,
                0, 0, 0,
                DateTimeKind.Utc).AddMonths(-5);

            var monthlyCounts = await _db.Issues
                .AsNoTracking()
                .Where(x =>
                    x.IssueType ==
                        IssueTypeLookup.PublicCivic &&
                    x.CreatedAt >= firstMonth)
                .GroupBy(x => new
                {
                    x.CreatedAt.Year,
                    x.CreatedAt.Month
                })
                .Select(group => new
                {
                    group.Key.Year,
                    group.Key.Month,
                    Count = group.Count()
                })
                .ToListAsync();

            var months = new List<AdminMonthViewModel>();

            for (int i = 0; i < 6; i++)
            {
                DateTime date = firstMonth.AddMonths(i);

                int count = monthlyCounts
                    .Where(x =>
                        x.Year == date.Year &&
                        x.Month == date.Month)
                    .Sum(x => x.Count);

                months.Add(new AdminMonthViewModel
                {
                    Label = date.ToString("MMM"),
                    Count = count
                });
            }

            int highest = Math.Max(
                1, months.Max(x => x.Count));

            foreach (var month in months)
            {
                month.HeightPercent =
                    month.Count == 0
                        ? 0
                        : Math.Max(
                            8,
                            (int)Math.Round(
                                month.Count * 100.0 / highest));
            }

            model.MonthlyTrend = months;

            // =======================================
            // CURRENT ADMIN'S NOTIFICATIONS
            // =======================================

            var notifications =
                await _notifications.GetMineAsync(actorId);

            model.UnreadNotifications =
                notifications.Count(x => !x.IsRead);

            model.RecentNotifications = notifications
                .OrderByDescending(x => x.CreatedAt)
                .Take(3)
                .ToList();

            return View(model);
        }
    }
}
