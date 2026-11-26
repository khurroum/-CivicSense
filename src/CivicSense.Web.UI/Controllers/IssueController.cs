
using CivicSense.Entities;
using CivicSense.DataAccess;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public class IssueController : Controller
    {
        private readonly IIssueService _issues;
        private readonly ICategoryService _categories;

        public IssueController(
            IIssueService issues,
            ICategoryService categories)
        {
            _issues = issues;
            _categories = categories;
        }

        private int CurrentUserId
        {
            get
            {
                string? value = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!int.TryParse(value, out int userId))
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");

                return userId;
            }
        }

        // GET: /Issue

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Index(
            [FromServices] IIssueModerationService moderation)
        {
            int residentId = CurrentUserId;

            // Only the logged-in Resident's active reports.
            var issues = await _issues.GetMyIssuesAsync(residentId);

            // Only the same Resident's public submission decisions.
            var moderationRows = await moderation.GetMineAsync(residentId);

            // Read public category names without requesting
            // category-management permissions.
            var categories = await _categories.GetActiveAsync();

            var moderationByIssue = moderationRows
                .GroupBy(x => x.IssueId)
                .ToDictionary(
                    group => group.Key,
                    group => group.First());

            var categoryNames = categories
                .ToDictionary(x => x.Id, x => x.Name);

            var rows = issues
                .OrderByDescending(x => x.CreatedAt)
                .Select(issue =>
                {
                    moderationByIssue.TryGetValue(
                        issue.Id, out var moderationInfo);

                    categoryNames.TryGetValue(
                        issue.CategoryId, out var categoryName);

                    return new MyIssueItemViewModel
                    {
                        Issue = issue,

                        CategoryName = categoryName
                            ?? $"Category #{issue.CategoryId}",

                        // Private issues have no public moderation.
                        ModerationStatus =
                            issue.IssueType == IssueTypeLookup.PublicCivic
                                ? moderationInfo?.Status
                                : null,

                        ModerationReason =
                            issue.IssueType == IssueTypeLookup.PublicCivic
                                ? moderationInfo?.RejectionReason
                                : null
                    };
                })
                .ToList();

            return View(new MyIssuesViewModel
            {
                Reports = rows
            });
        }


        // GET: /Issue/Details/5

        [HttpGet]
        public async Task<IActionResult> Details(
            int id,
            [FromServices] ApplicationDbContext db,
            [FromServices] IIssueCommentService commentService,
            [FromServices] IPermissionService permissionService)
        {
            if (id <= 0)
                return NotFound();

            int actorId = CurrentUserId;

            // FIRST: enforce existing issue visibility rules.
            // Only the owner, an authorized Admin, or
            // assigned Staff can access this issue.
            var issue = await _issues.GetByIdAsync(
                id, actorId);

            if (issue == null)
                return NotFound();

            bool isOwner = issue.ReporterId == actorId;
            bool isAdmin = User.IsInRole("Admin");
            bool isStaff = User.IsInRole("Staff");

            bool canModerate = isAdmin &&
                await permissionService.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ModerateIssues);

            // SECOND: load display metadata only after
            // the existing service has authorized access.
            var details = await db.Issues
                .AsNoTracking()
                .Where(x => x.Id == id && !x.IsArchived)
                .Select(x => new
                {
                    CategoryName = x.Category.Name,
                    ReporterName = x.Reporter.FullName,
                    x.ModerationStatus,
                    x.ModerationReason,
                    x.ModeratedAt,
                    x.UpdatedAt,
                    x.ResolvedAt
                })
                .SingleOrDefaultAsync();

            if (details == null)
                return NotFound();

            // Comment service hides internal notes from
            // anyone who isn't allowed to read them.
            var comments = await commentService.GetByIssueAsync(
                id, actorId);

            // Show a simple status event timeline to all
            // authorized viewers, without exposing internal
            // workflow notes or actor details.
            var recentWorkflow = await db.IssueStatusHistories
                .AsNoTracking()
                .Where(x => x.IssueId == id)
                .OrderByDescending(x => x.ChangedAt)
                .ThenByDescending(x => x.Id)
                .Take(6)
                .Select(x => new IssueDetailsHistoryItem
                {
                    Status = x.NewStatus,
                    ChangedAt = x.ChangedAt
                })
                .ToListAsync();

            string? workflowRejectionReason = null;

            if (issue.Status == IssueStatusLookup.Rejected)
            {
                if (isOwner)
                {
                    // Already filtered for the report owner
                    // by IIssueService.GetByIdAsync.
                    workflowRejectionReason = issue.RejectionReason;
                }
                else if (isAdmin)
                {
                    workflowRejectionReason =
                        await db.IssueStatusHistories
                            .AsNoTracking()
                            .Where(x =>
                                x.IssueId == id &&
                                x.NewStatus ==
                                    IssueStatusLookup.Rejected)
                            .OrderByDescending(x => x.ChangedAt)
                            .ThenByDescending(x => x.Id)
                            .Select(x => x.Note)
                            .FirstOrDefaultAsync();
                }
            }

            bool isPublic =
                issue.IssueType == IssueTypeLookup.PublicCivic;

            var model = new IssueDetailsViewModel
            {
                Issue = issue,

                CategoryName = details.CategoryName,
                ReporterName = details.ReporterName,

                IsOwner = isOwner,
                IsAdmin = isAdmin,
                IsStaff = isStaff,
                CanModerate = canModerate,

                // Private reports have no public-civic
                // approval status to display.
                ModerationStatus = isPublic
                    ? details.ModerationStatus
                    : null,

                // Only the owner or an authorized moderator
                // can see a submission rejection reason.
                ModerationReason =
                    isPublic &&
                    details.ModerationStatus ==
                        IssueModerationStatusLookup.Rejected &&
                    (isOwner || canModerate)
                        ? details.ModerationReason
                        : null,

                ModeratedAt = isPublic
                    ? details.ModeratedAt
                    : null,

                UpdatedAt = details.UpdatedAt,
                ResolvedAt = details.ResolvedAt,

                WorkflowRejectionReason = workflowRejectionReason,

                TotalComments = comments.Count,

                RecentComments = comments
                    .OrderByDescending(x => x.CreatedAt)
                    .Take(4)
                    .ToList(),

                RecentWorkflow = recentWorkflow
            };

            return View(model);
        }


        // GET: /Issue/Create
        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Create()
        {
            await LoadCategoriesAsync();

            return View(new IssueCreateDto
            {
                IssueType = IssueTypeLookup.PublicCivic
            });
        }

        // POST: /Issue/Create
        [HttpPost]
        [Authorize(Roles = "Resident")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            IssueCreateDto model)
        {
            if (!ModelState.IsValid)
            {
                await LoadCategoriesAsync(model.CategoryId);
                return View(model);
            }

            try
            {
                var created = await _issues.CreateAsync(
                    model, CurrentUserId);

                TempData["SuccessMessage"] =
                    "Issue submitted successfully.";

                return RedirectToAction(
                    nameof(Details),
                    new { id = created.Id });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(
                    string.Empty, ex.Message);

                await LoadCategoriesAsync(model.CategoryId);
                return View(model);
            }
        }

        // GET: /Issue/Edit/5
        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Edit(int id)
        {
            var issue = await _issues.GetByIdAsync(
                id, CurrentUserId);

            if (issue == null)
                return NotFound();

            if (issue.ReporterId != CurrentUserId)
                return Forbid();

            if (issue.Status != IssueStatusLookup.Reported &&
                issue.Status != IssueStatusLookup.NeedsInformation)
            {
                TempData["ErrorMessage"] =
                    "This issue can no longer be edited.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            var model = new IssueUpdateDto
            {
                Title = issue.Title,
                Description = issue.Description,
                Address = issue.Address,
                CategoryId = issue.CategoryId,
                Latitude = issue.Latitude,
                Longitude = issue.Longitude,

                // Preserve the database version
                // when opening the Edit form.
                RowVersion = issue.RowVersion.ToArray()
            };

            ViewBag.IssueId = id;

            await LoadCategoriesAsync(model.CategoryId);

            return View(model);
        }

        // POST: /Issue/Edit/5
        [HttpPost]
        [Authorize(Roles = "Resident")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id, IssueUpdateDto model)
        {
            ViewBag.IssueId = id;

            if (!ModelState.IsValid)
            {
                await LoadCategoriesAsync(model.CategoryId);
                return View(model);
            }

            try
            {
                bool success = await _issues.UpdateAsync(
                    id, model, CurrentUserId);

                if (!success)
                    return NotFound();

                TempData["SuccessMessage"] =
                    "Issue updated successfully.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }
            catch (DbUpdateConcurrencyException)
            {
                // The database record has changed
                // since the Edit form was opened.
                TempData["ErrorMessage"] =
                    "This issue was updated by another user. " +
                    "Your changes were not saved. " +
                    "Please review the latest issue information.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(
                    string.Empty, ex.Message);

                await LoadCategoriesAsync(model.CategoryId);
                return View(model);
            }
        }

        // POST: /Issue/Archive/5
        [HttpPost]
        [Authorize(Roles = "Resident")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Archive(int id)
        {
            try
            {
                bool success = await _issues.ArchiveAsync(
                    id, CurrentUserId);

                if (!success)
                    return NotFound();

                TempData["SuccessMessage"] =
                    "Issue archived successfully.";

                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;

                return RedirectToAction(
                    nameof(Details), new { id });
            }
        }

        private async Task LoadCategoriesAsync(
            int? selectedCategoryId = null)
        {
            var categories = await _categories.GetActiveAsync();

            ViewBag.Categories = new SelectList(
                categories,
                "Id",
                "Name",
                selectedCategoryId);
        }
    }
}
