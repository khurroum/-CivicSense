
using System.ComponentModel.DataAnnotations;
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
    [Authorize(Roles = "Staff")]
    public class StaffDashboardController : Controller
    {
        private readonly IIssueWorkflowService _workflow;
        private readonly INotificationService _notifications;
        private readonly ApplicationDbContext _db;

        public StaffDashboardController(
            IIssueWorkflowService workflow,
            INotificationService notifications,
            ApplicationDbContext db)
        {
            _workflow = workflow;
            _notifications = notifications;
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

        // =====================================
        // GET /StaffDashboard/Index
        // =====================================
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            int staffId = CurrentUserId;

            // This service verifies the Staff account
            // and returns only assigned, approved
            // Public Civic issues.
            var assignments = await _workflow
                .GetMyAssignmentsAsync(staffId);

            var notifications = await _notifications
                .GetMineAsync(staffId);

            var active = assignments
                .Where(x =>
                    x.Status == IssueStatusLookup.Assigned ||
                    x.Status == IssueStatusLookup.InProgress)
                .ToList();

            var resolved = assignments
                .Where(x =>
                    x.Status == IssueStatusLookup.Resolved)
                .ToList();

            var model = new StaffDashboardViewModel
            {
                UserId = staffId,

                FullName =
                    User.FindFirstValue(ClaimTypes.Name)
                    ?? "Staff",

                ActiveCount = active.Count,

                AwaitingStartCount = active.Count(x =>
                    x.Status == IssueStatusLookup.Assigned),

                InProgressCount = active.Count(x =>
                    x.Status == IssueStatusLookup.InProgress),

                ResolvedCount = resolved.Count,

                UrgentCount = active.Count(x =>
                    x.Priority == IssuePriorityLookup.High ||
                    x.Priority == IssuePriorityLookup.Critical),

                UnreadNotifications =
                    notifications.Count(x => !x.IsRead),

                // Highest priority tasks first.
                PriorityAssignments = active
                    .Where(x =>
                        x.Priority == IssuePriorityLookup.High ||
                        x.Priority == IssuePriorityLookup.Critical)
                    .OrderByDescending(x => x.Priority)
                    .ThenBy(x =>
                        x.ExpectedCompletionAt
                        ?? DateTime.MaxValue)
                    .Take(4)
                    .ToList(),

                // All active work ordered by priority.
                CurrentAssignments = active
                    .OrderByDescending(x => x.Priority)
                    .ThenBy(x => x.AssignedAt)
                    .ToList(),

                RecentlyResolved = resolved
                    .OrderByDescending(x => x.AssignedAt)
                    .Take(4)
                    .ToList(),

                RecentNotifications = notifications
                    .OrderByDescending(x => x.CreatedAt)
                    .Take(4)
                    .ToList()
            };

            // =====================================
            // RECENT WORKFLOW ACTIVITY
            // =====================================
            // Use the issue IDs returned by the
            // authorized assignment service.
            var permittedIssueIds = assignments
                .Select(x => x.IssueId)
                .Distinct()
                .ToList();

            if (permittedIssueIds.Count > 0)
            {
                model.RecentActivity =
                    await _db.IssueStatusHistories
                        .AsNoTracking()
                        .Where(x =>
                            permittedIssueIds.Contains(x.IssueId) &&
                            !x.Issue.IsArchived &&
                            x.Issue.IssueType ==
                                IssueTypeLookup.PublicCivic &&
                            x.Issue.ModerationStatus ==
                                IssueModerationStatusLookup.Approved &&
                            x.Issue.Assignments.Any(a =>
                                a.StaffId == staffId &&
                                a.IsActive) &&
                            (
                                x.NewStatus ==
                                    IssueStatusLookup.Assigned ||
                                x.NewStatus ==
                                    IssueStatusLookup.InProgress ||
                                x.NewStatus ==
                                    IssueStatusLookup.Resolved
                            ))
                        .OrderByDescending(x => x.ChangedAt)
                        .ThenByDescending(x => x.Id)
                        .Take(6)
                        .Select(x =>
                            new StaffDashboardActivityViewModel
                            {
                                IssueId = x.IssueId,
                                IssueTitle = x.Issue.Title,
                                NewStatus = x.NewStatus,
                                ChangedByName =
                                    x.ChangedBy.FullName,
                                Note = x.Note,
                                ChangedAt = x.ChangedAt
                            })
                        .ToListAsync();
            }

            return View(model);
        }

        // =====================================
        // START AN ASSIGNED ISSUE
        // =====================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> StartWork(int id)
        {
            if (id <= 0)
                return NotFound();

            return await ExecuteWorkflowAsync(
                () => _workflow.StartWorkAsync(
                    id, CurrentUserId),
                "Work started successfully.");
        }

        // =====================================
        // RESOLVE AN IN-PROGRESS ISSUE
        // =====================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Resolve(int id)
        {
            if (id <= 0)
                return NotFound();

            return await ExecuteWorkflowAsync(
                () => _workflow.ResolveAsync(
                    id, CurrentUserId),
                "Issue marked as resolved.");
        }

        // =====================================
        // SAFE WORKFLOW RESPONSE HANDLING
        // =====================================
        private async Task<IActionResult> ExecuteWorkflowAsync(
            Func<Task> operation,
            string successMessage)
        {
            try
            {
                await operation();

                TempData["SuccessMessage"] =
                    successMessage;
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "This issue was changed by another user. " +
                    "Refresh and try again.";
            }
            catch (DbUpdateException)
            {
                TempData["ErrorMessage"] =
                    "The work update could not be saved. " +
                    "Refresh and try again.";
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] =
                    "The requested issue was not found.";
            }

            // Ownership and authorization errors are
            // deliberately not swallowed. The existing
            // global exception handler returns HTTP 403.
            return RedirectToAction(nameof(Index));
        }
    }
}
