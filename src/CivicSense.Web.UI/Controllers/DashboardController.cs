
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
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IIssueService _issues;
        private readonly IIssueModerationService _moderation;
        private readonly INotificationService _notifications;
        private readonly ICategoryService _categories;

        public DashboardController(
            IIssueService issues,
            IIssueModerationService moderation,
            INotificationService notifications,
            ICategoryService categories,
            ApplicationDbContext db)
        {
            _issues = issues;
            _moderation = moderation;
            _notifications = notifications;
            _categories = categories;
            _db = db;
        }

        private int CurrentUserId
        {
            get
            {
                string? value = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!int.TryParse(value, out int userId)
                    || userId <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return userId;
            }
        }

        // ============================================
        // MAIN ROUTE — REDIRECT BY ACCOUNT ROLE
        // ============================================
        [HttpGet]
        public IActionResult Index()
        {
            if (User.IsInRole("Resident"))
            {
                return RedirectToAction(
                    nameof(Resident));
            }

            if (User.IsInRole("Admin"))
            {
                return RedirectToAction(
                    "Index",
                    "AdminDashboard");
            }

            // NEW: Staff dashboard.
            if (User.IsInRole("Staff"))
            {
                return RedirectToAction(
                    "Index",
                    "StaffDashboard");
            }

            return Forbid();
        }

        // ============================================
        // RESIDENT DASHBOARD — PRESERVED FROM STEP 2
        // ============================================
        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Resident([FromServices] ApplicationDbContext db)
        {
            int actorId = CurrentUserId;

            // Load the current resident's profile picture.
            var profileImagePath = await db.Users
                .AsNoTracking()
                .Where(x => x.Id == actorId && x.IsActive)
                .Select(x => x.ProfileImagePath)
                .FirstOrDefaultAsync();

            // Load the existing resident profile photo path.

            var issues = await _issues
                .GetMyIssuesAsync(actorId);

            var approvalUpdates = await _moderation
                .GetMineAsync(actorId);

            var notifications = await _notifications
                .GetMineAsync(actorId);

            var activeCategories = await _categories
                .GetActiveAsync();

            var approvalLookup = approvalUpdates
                .ToDictionary(
                    x => x.IssueId,
                    x => x);

            var categoryLookup = activeCategories
                .ToDictionary(
                    x => x.Id,
                    x => x.Name);

            var reports = issues
                .OrderByDescending(x => x.CreatedAt)
                .Select(issue =>
                {
                    approvalLookup.TryGetValue(
                        issue.Id,
                        out var approval);

                    categoryLookup.TryGetValue(
                        issue.CategoryId,
                        out var categoryName);

                    return new ResidentDashboardIssueViewModel
                    {
                        Id = issue.Id,

                        Title = issue.Title,

                        CategoryName = categoryName
                            ?? "Previous category",

                        Address = issue.Address,

                        IssueType = issue.IssueType,

                        WorkflowStatus = issue.Status,

                        Priority = issue.Priority,

                        CreatedAt = issue.CreatedAt,

                        ModerationStatus =
                            issue.IssueType ==
                                IssueTypeLookup.PublicCivic
                                ? approval?.Status
                                : null
                    };
                })
                .ToList();

            var model = new ResidentDashboardViewModel
            {
                UserId = actorId,
                ProfileImagePath = profileImagePath,

                FullName =
                    User.FindFirstValue(ClaimTypes.Name)
                    ?? "Resident",

                TotalReports = reports.Count,

                PendingApproval = reports.Count(x =>
                    x.IsPublic &&
                    x.ModerationStatus ==
                        IssueModerationStatusLookup.Pending),

                UnderReview = reports.Count(x =>
                    x.IsPublic &&
                    x.ModerationStatus ==
                        IssueModerationStatusLookup.Approved &&
                    x.WorkflowStatus ==
                        IssueStatusLookup.UnderReview),

                ActiveWork = reports.Count(x =>
                    x.IsPublic &&
                    x.ModerationStatus ==
                        IssueModerationStatusLookup.Approved &&
                    (
                        x.WorkflowStatus ==
                            IssueStatusLookup.Assigned ||
                        x.WorkflowStatus ==
                            IssueStatusLookup.InProgress
                    )),

                Resolved = reports.Count(x =>
                    x.WorkflowStatus ==
                        IssueStatusLookup.Resolved),

                Rejected = reports.Count(x =>
                    (
                        x.IsPublic &&
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Rejected
                    )
                    ||
                    x.WorkflowStatus ==
                        IssueStatusLookup.Rejected),

                PublicReports = reports.Count(x =>
                    x.IsPublic),

                PrivateReports = reports.Count(x =>
                    !x.IsPublic),

                UnreadNotifications =
                    notifications.Count(x => !x.IsRead),

                RecentReports = reports
                    .Take(5)
                    .ToList(),

                ApprovalUpdates = approvalUpdates
                    .OrderByDescending(x => x.SubmittedAt)
                    .Take(4)
                    .ToList(),

                RecentNotifications = notifications
                    .OrderByDescending(x => x.CreatedAt)
                    .Take(4)
                    .ToList()
            };

            return View(model);
        }
    }
}
