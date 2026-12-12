
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    public sealed class DelegatedOperationsDashboardViewModel
    {
        public bool CanModerate { get; set; }
        public bool CanManageCategories { get; set; }
        public bool CanViewReports { get; set; }

        public int PendingPublicIssues { get; set; }
        public int ApprovedPublicIssues { get; set; }
        public int ResolvedPublicIssues { get; set; }
    }

    public sealed class DelegatedModerationItem
    {
        public int Id { get; set; }
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string Address { get; set; } = "";
        public string CategoryName { get; set; } = "";
        public string ReporterName { get; set; } = "";
        public DateTime CreatedAt { get; set; }

        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();

        public List<int> EvidenceIds { get; set; }
            = new();
    }

    [Authorize(Roles = "Staff,Admin")]
    public sealed class DelegatedOperationsController
        : Controller
    {
        private const string EvidenceFolder =
            "PrivateIssueEvidence";

        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;
        private readonly IWebHostEnvironment _environment;

        public DelegatedOperationsController(
            ApplicationDbContext db,
            IPermissionService permissions,
            IWebHostEnvironment environment)
        {
            _db = db;
            _permissions = permissions;
            _environment = environment;
        }

        private int ActorId
        {
            get
            {
                string? raw = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!int.TryParse(raw, out int id) ||
                    id <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        private async Task<bool> CanAsync(string permission)
        {
            int actorId = ActorId;

            bool activeOperator = await _db.Users
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == actorId &&
                    x.IsActive &&
                    (
                        x.Role == UserRoleLookup.Staff ||
                        x.Role == UserRoleLookup.Admin
                    ));

            return activeOperator &&
                await _permissions.HasPermissionAsync(
                    actorId, permission);
        }

        // =======================================
        // LIMITED OPERATIONS DASHBOARD
        // =======================================

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            bool canModerate =
                await CanAsync(PermissionCodes.ModerateIssues);

            bool canManageCategories =
                await CanAsync(PermissionCodes.ManageCategories);

            bool canViewReports =
                await CanAsync("Reports.View");

            if (!canModerate &&
                !canManageCategories &&
                !canViewReports)
            {
                return Forbid();
            }

            var model =
                new DelegatedOperationsDashboardViewModel
                {
                    CanModerate = canModerate,
                    CanManageCategories = canManageCategories,
                    CanViewReports = canViewReports
                };

            if (canModerate)
            {
                model.PendingPublicIssues =
                    await _db.Issues
                        .AsNoTracking()
                        .CountAsync(x =>
                            !x.IsArchived &&
                            x.IssueType ==
                                IssueTypeLookup.PublicCivic &&
                            x.ModerationStatus ==
                                IssueModerationStatusLookup.Pending &&
                            x.Status ==
                                IssueStatusLookup.Reported);
            }

            if (canViewReports)
            {
                model.ApprovedPublicIssues =
                    await _db.Issues
                        .AsNoTracking()
                        .CountAsync(x =>
                            !x.IsArchived &&
                            x.IssueType ==
                                IssueTypeLookup.PublicCivic &&
                            x.ModerationStatus ==
                                IssueModerationStatusLookup.Approved);

                model.ResolvedPublicIssues =
                    await _db.Issues
                        .AsNoTracking()
                        .CountAsync(x =>
                            !x.IsArchived &&
                            x.IssueType ==
                                IssueTypeLookup.PublicCivic &&
                            x.ModerationStatus ==
                                IssueModerationStatusLookup.Approved &&
                            x.Status ==
                                IssueStatusLookup.Resolved);
            }

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(model);
        }

        // =======================================
        // PENDING PUBLIC ISSUE SUBMISSIONS
        // =======================================

        [HttpGet]
        public async Task<IActionResult> Pending()
        {
            if (!await CanAsync(
                PermissionCodes.ModerateIssues))
            {
                return Forbid();
            }

            var items = await _db.Issues
                .AsNoTracking()
                .Where(x =>
                    !x.IsArchived &&
                    x.IssueType ==
                        IssueTypeLookup.PublicCivic &&
                    x.ModerationStatus ==
                        IssueModerationStatusLookup.Pending &&
                    x.Status ==
                        IssueStatusLookup.Reported)
                .OrderBy(x => x.CreatedAt)
                .Take(100)
                .Select(x => new DelegatedModerationItem
                {
                    Id = x.Id,
                    Title = x.Title,
                    Description = x.Description,
                    Address = x.Address,
                    CategoryName = x.Category.Name,
                    ReporterName = x.Reporter.FullName,
                    CreatedAt = x.CreatedAt,
                    RowVersion = x.RowVersion
                })
                .ToListAsync();

            var ids = items.Select(x => x.Id).ToList();

            if (ids.Count > 0)
            {
                var images = await _db.IssueImages
                    .AsNoTracking()
                    .Where(x =>
                        ids.Contains(x.IssueId) &&
                        x.IsCurrent &&
                        !x.IsWithdrawn &&
                        !x.Issue.IsArchived &&
                        x.Issue.IssueType ==
                            IssueTypeLookup.PublicCivic &&
                        x.Issue.ModerationStatus ==
                            IssueModerationStatusLookup.Pending &&
                        x.Issue.Status ==
                            IssueStatusLookup.Reported)
                    .Select(x => new
                    {
                        x.Id,
                        x.IssueId
                    })
                    .ToListAsync();

                var imageLookup = images
                    .GroupBy(x => x.IssueId)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(x => x.Id).ToList());

                foreach (var item in items)
                {
                    if (imageLookup.TryGetValue(
                        item.Id, out var imageIds))
                    {
                        item.EvidenceIds = imageIds;
                    }
                }
            }

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(items);
        }

        // =======================================
        // AUTHORIZED EVIDENCE — PUBLIC ONLY
        // =======================================

        [HttpGet]
        public async Task<IActionResult> Evidence(int id)
        {
            if (!await CanAsync(
                PermissionCodes.ModerateIssues))
            {
                return Forbid();
            }

            if (id <= 0)
                return NotFound();

            var image = await _db.IssueImages
                .AsNoTracking()
                .Where(x =>
                    x.Id == id &&
                    x.IsCurrent &&
                    !x.IsWithdrawn &&
                    !x.Issue.IsArchived &&
                    x.Issue.IssueType ==
                        IssueTypeLookup.PublicCivic &&
                    x.Issue.ModerationStatus ==
                        IssueModerationStatusLookup.Pending &&
                    x.Issue.Status ==
                        IssueStatusLookup.Reported)
                .Select(x => new
                {
                    x.FilePath,
                    x.ContentType
                })
                .SingleOrDefaultAsync();

            if (image == null)
                return NotFound();

            string name = Path.GetFileName(image.FilePath);

            if (string.IsNullOrWhiteSpace(name) ||
                name != image.FilePath)
            {
                return NotFound();
            }

            if (image.ContentType != "image/jpeg" &&
                image.ContentType != "image/png" &&
                image.ContentType != "image/webp")
            {
                return NotFound();
            }

            string path = Path.Combine(
                _environment.ContentRootPath,
                EvidenceFolder,
                name);

            if (!System.IO.File.Exists(path))
                return NotFound();

            Response.Headers["Cache-Control"] =
                "private, no-store, max-age=0";

            Response.Headers["X-Content-Type-Options"] =
                "nosniff";

            return PhysicalFile(
                path,
                image.ContentType,
                enableRangeProcessing: false);
        }

        // =======================================
        // APPROVE PUBLIC ISSUE
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Approve(
            int id,
            string rowVersion)
        {
            return DecideAsync(
                id,
                rowVersion,
                approved: true,
                reason: null);
        }

        // =======================================
        // REJECT PUBLIC ISSUE
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Reject(
            int id,
            string rowVersion,
            string? reason)
        {
            return DecideAsync(
                id,
                rowVersion,
                approved: false,
                reason: reason);
        }

        // =======================================
        // CENTRALIZED MODERATION DECISION
        // =======================================

        private async Task<IActionResult> DecideAsync(
            int id,
            string? rowVersion,
            bool approved,
            string? reason)
        {
            if (!await CanAsync(
                PermissionCodes.ModerateIssues))
            {
                return Forbid();
            }

            if (id <= 0)
                return NotFound();

            if (!approved)
            {
                reason = reason?.Trim();

                if (string.IsNullOrWhiteSpace(reason) ||
                    reason.Length < 10 ||
                    reason.Length > 1000)
                {
                    TempData["ErrorMessage"] =
                        "A rejection reason of 10 to " +
                        "1,000 characters is required.";

                    return RedirectToAction(nameof(Pending));
                }
            }

            byte[] version;

            try
            {
                version = Convert.FromBase64String(
                    rowVersion ?? "");
            }
            catch (FormatException)
            {
                TempData["ErrorMessage"] =
                    "Invalid issue version. Refresh the queue.";

                return RedirectToAction(nameof(Pending));
            }

            if (version.Length != 8)
            {
                TempData["ErrorMessage"] =
                    "Invalid issue version. Refresh the queue.";

                return RedirectToAction(nameof(Pending));
            }

            var issue = await _db.Issues
                .SingleOrDefaultAsync(x =>
                    x.Id == id &&
                    !x.IsArchived &&
                    x.IssueType ==
                        IssueTypeLookup.PublicCivic);

            if (issue == null)
                return NotFound();

            // Operators cannot moderate submissions
            // that they reported themselves.
            if (issue.ReporterId == ActorId)
                return Forbid();

            if (issue.ModerationStatus !=
                    IssueModerationStatusLookup.Pending ||
                issue.Status != IssueStatusLookup.Reported)
            {
                TempData["ErrorMessage"] =
                    "This submission is no longer pending.";

                return RedirectToAction(nameof(Pending));
            }

            if (!issue.RowVersion.SequenceEqual(version))
            {
                TempData["ErrorMessage"] =
                    "This submission changed. Refresh the queue.";

                return RedirectToAction(nameof(Pending));
            }

            // SQL Server rowversion concurrency check.
            _db.Entry(issue)
                .Property(x => x.RowVersion)
                .OriginalValue = version;

            byte previous = issue.ModerationStatus;

            byte next = approved
                ? IssueModerationStatusLookup.Approved
                : IssueModerationStatusLookup.Rejected;

            DateTime now = DateTime.UtcNow;

            issue.ModerationStatus = next;
            issue.ModerationReason =
                approved ? null : reason;
            issue.ModeratedById = ActorId;
            issue.ModeratedAt = now;
            issue.UpdatedAt = now;

            _db.Set<IssueModerationAudit>().Add(
                new IssueModerationAudit
                {
                    IssueId = issue.Id,
                    OldStatus = previous,
                    NewStatus = next,
                    ChangedById = ActorId,
                    Note = approved
                        ? "Submission approved."
                        : reason,
                    ChangedAt = now
                });

            _db.Notifications.Add(new Notification
            {
                UserId = issue.ReporterId,
                IssueId = issue.Id,
                Title = approved
                    ? "Issue submission approved"
                    : "Issue submission rejected",
                Message = approved
                    ? "Your public issue has been approved " +
                      "and sent for operational review."
                    : "Your public issue was rejected. Reason: " +
                      reason,
                NotificationType = "IssueModeration",
                IsRead = false,
                CreatedAt = now
            });

            try
            {
                // Decision, audit and notification are
                // saved as one EF Core unit of work.
                await _db.SaveChangesAsync();

                TempData["SuccessMessage"] = approved
                    ? "Issue approved. Resident notified."
                    : "Issue rejected. Resident notified.";
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "Another reviewer already changed " +
                    "this issue. Refresh the queue.";
            }

            return RedirectToAction(nameof(Pending));
        }
    }
}

