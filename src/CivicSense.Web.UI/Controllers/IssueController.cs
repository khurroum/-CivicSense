
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public class IssueController : Controller
    {
        private const int MaxImages = 5;
        internal const long MaxImageSize = 5 * 1024 * 1024;
        internal const string EvidenceFolder = "PrivateIssueEvidence";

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

                if (!int.TryParse(value, out int id) || id <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        // ==========================================
        // MY ISSUES
        // ==========================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Index(
            [FromServices] IIssueModerationService moderation,
            [FromServices] IIssueVerificationService verification,
            [FromServices] IWorkQueueService queue,
            [FromServices] ApplicationDbContext db)
        {
            int actorId = CurrentUserId;

            var verificationStates =
                await verification.GetMyStatesAsync(actorId);

            var places = await queue.GetIssuePlacesAsync(actorId);

            var waitingIds = (await db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Where(x =>
                    x.Issue.ReporterId == actorId &&
                    x.Status ==
                        PrivateServiceNeed.WaitingForProvider)
                .Select(x => x.IssueId)
                .ToListAsync())
                .ToHashSet();

            var issues = await _issues.GetMyIssuesAsync(actorId);
            var moderationRows = await moderation.GetMineAsync(actorId);
            var categories = await _categories.GetActiveAsync();

            var moderationByIssue = moderationRows
                .GroupBy(x => x.IssueId)
                .ToDictionary(x => x.Key, x => x.First());

            var categoryNames = categories
                .ToDictionary(x => x.Id, x => x.Name);

            var reports = issues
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

                        Verification = verificationStates
                            .GetValueOrDefault(issue.Id),

                        Place = places.GetValueOrDefault(issue.Id),
                        WaitingForProvider =
                            waitingIds.Contains(issue.Id),

                        CategoryName = categoryName ??
                            $"Category #{issue.CategoryId}",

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
                Reports = reports
            });
        }

        // ==========================================
        // ISSUE DETAILS
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> Details(
            int id,
            [FromServices] ApplicationDbContext db,
            [FromServices] IIssueCommentService commentService,
            [FromServices] IPermissionService permissionService,
            [FromServices] IIssueVerificationService verification,
            [FromServices] IWorkQueueService queue)
        {
            if (id <= 0)
                return NotFound();

            int actorId = CurrentUserId;

            var issue = await GetAuthorizedIssueAsync(
                id, actorId, permissionService);

            if (issue == null)
                return NotFound();

            bool isOwner = issue.ReporterId == actorId;
            bool isAdmin = User.IsInRole("Admin");
            bool isStaff = User.IsInRole("Staff");

            bool canModerate = isAdmin &&
                await permissionService.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ModerateIssues);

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

            var comments = await commentService.GetByIssueAsync(
                id, actorId);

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

            string? workflowReason = null;

            if (issue.Status == IssueStatusLookup.Rejected)
            {
                if (isOwner)
                {
                    workflowReason = issue.RejectionReason;
                }
                else if (canModerate)
                {
                    workflowReason = await db.IssueStatusHistories
                        .AsNoTracking()
                        .Where(x =>
                            x.IssueId == id &&
                            x.NewStatus == IssueStatusLookup.Rejected)
                        .OrderByDescending(x => x.ChangedAt)
                        .ThenByDescending(x => x.Id)
                        .Select(x => x.Note)
                        .FirstOrDefaultAsync();
                }
            }

            bool isPublic =
                issue.IssueType == IssueTypeLookup.PublicCivic;

            var evidence = await db.IssueImages
                .AsNoTracking()
                .Where(x =>
                    x.IssueId == id &&
                    x.IsCurrent &&
                    !x.IsWithdrawn)
                .OrderBy(x => x.Id)
                .Select(x => new IssueEvidenceViewModel
                {
                    Id = x.Id,
                    FileName = x.FileName
                })
                .ToListAsync();

            // Serial number, or the note that it is still pending.
            var place = (await queue.GetIssuePlacesAsync(
                    issue.ReporterId))
                .GetValueOrDefault(id);

            QueueTicketViewModel? ticket;

            if (isPublic)
            {
                ticket = QueueTicketViewModel.ForPublic(
                    place, isOwner);
            }
            else
            {
                var need = await db.Set<PrivateServiceNeed>()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.IssueId == id);

                string? providerName = place == null
                    ? null
                    : await db.ServiceProviders
                        .Where(x => x.Id == place.WorkerId)
                        .Select(x => x.BusinessName)
                        .FirstOrDefaultAsync();

                ticket = QueueTicketViewModel.ForPrivate(
                    need, place, providerName, isOwner);
            }

            var model = new IssueDetailsViewModel
            {
                Issue = issue,
                CategoryName = details.CategoryName,
                ReporterName = details.ReporterName,

                IsOwner = isOwner,
                IsAdmin = isAdmin,
                IsStaff = isStaff,
                CanModerate = canModerate,

                ModerationStatus = isPublic
                    ? details.ModerationStatus : null,

                ModerationReason =
                    isPublic &&
                    details.ModerationStatus ==
                        IssueModerationStatusLookup.Rejected &&
                    (isOwner || canModerate)
                        ? details.ModerationReason
                        : null,

                ModeratedAt = isPublic
                    ? details.ModeratedAt : null,

                UpdatedAt = details.UpdatedAt,
                ResolvedAt = details.ResolvedAt,

                WorkflowRejectionReason = workflowReason,
                TotalComments = comments.Count,

                RecentComments = comments
                    .OrderByDescending(x => x.CreatedAt)
                    .Take(4)
                    .ToList(),

                RecentWorkflow = recentWorkflow,
                Evidence = evidence,
                Ticket = ticket,
                Verification = await verification.GetAsync(
                    id, actorId)
            };

            return View(model);
        }

        // ==========================================
        // CREATE ISSUE: GET
        // ==========================================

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

        // ==========================================
        // CREATE ISSUE: POST
        // ==========================================

        [HttpPost]
        [Authorize(Roles = "Resident")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(30 * 1024 * 1024)]
        public async Task<IActionResult> Create(
            IssueCreateDto model,
            List<IFormFile>? evidence,
            [FromServices] ApplicationDbContext db,
            [FromServices] IWebHostEnvironment environment)
        {
            evidence ??= new List<IFormFile>();

            var validated = ValidateUploads(evidence, MaxImages);

            if (validated == null)
            {
                ModelState.AddModelError(
                    "evidence",
                    "Select up to five valid JPEG, PNG or WebP " +
                    "pictures, each no larger than 5 MB.");
            }

            ValidateCoordinates(
                model.Latitude,
                model.Longitude);

            if (!ModelState.IsValid)
            {
                await LoadCategoriesAsync(model.CategoryId);
                return View(model);
            }

            try
            {
                int actorId = CurrentUserId;

                var created = await _issues.CreateAsync(
                    model, actorId);

                if (validated!.Count > 0)
                {
                    try
                    {
                        var staged = await StageEvidenceAsync(
                            environment,
                            created.Id,
                            actorId,
                            validated);

                        try
                        {
                            db.IssueImages.AddRange(staged.Records);
                            await db.SaveChangesAsync();
                        }
                        catch
                        {
                            db.ChangeTracker.Clear();
                            DeleteStagedFiles(staged.PhysicalPaths);
                            throw;
                        }
                    }
                    catch (Exception ex) when (
                        ex is IOException ||
                        ex is UnauthorizedAccessException ||
                        ex is DbUpdateException)
                    {
                        TempData["ErrorMessage"] =
                            "The issue was created, but its pictures " +
                            "could not be saved. Please contact support.";
                    }
                }

                if (TempData["ErrorMessage"] == null)
                {
                    TempData["SuccessMessage"] =
                        "Issue submitted successfully.";
                }

                if (model.IssueType == IssueTypeLookup.PersonalPrivate)
                {
                    // CIVICSENSE_PRIVATE_REDIRECT
                    return RedirectToAction(
                        "MyIssues",
                        "PrivateService");
                }

                return RedirectToAction(
                    nameof(Details),
                    new { id = created.Id });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                await LoadCategoriesAsync(model.CategoryId);
                return View(model);
            }
        }

        // ==========================================
        // EDIT ISSUE: GET
        // ==========================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Edit(
            int id,
            [FromServices] ApplicationDbContext db)
        {
            if (id <= 0)
                return NotFound();

            int actorId = CurrentUserId;

            IssueDto? issue;

            try
            {
                issue = await _issues.GetByIdAsync(id, actorId);
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }

            if (issue == null)
                return NotFound();

            if (issue.ReporterId != actorId)
                return Forbid();

            if (!IsEditable(issue.Status))
            {
                TempData["ErrorMessage"] =
                    "This issue cannot be edited in its current status.";

                return RedirectToAction(
                    nameof(Details),
                    new { id });
            }

            var model = new IssueUpdateDto
            {
                Title = issue.Title,
                Description = issue.Description,
                Address = issue.Address,
                CategoryId = issue.CategoryId,
                Latitude = issue.Latitude,
                Longitude = issue.Longitude,
                RowVersion = issue.RowVersion.ToArray()
            };

            ViewBag.IssueId = id;

            await LoadEditEvidenceAsync(db, id);
            await LoadCategoriesAsync(model.CategoryId);

            return View(model);
        }

        // ==========================================
        // EDIT ISSUE: POST
        // TRANSACTIONAL EVIDENCE UPDATE
        // ==========================================

        [HttpPost]
        [Authorize(Roles = "Resident")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(30 * 1024 * 1024)]
        public async Task<IActionResult> Edit(
            int id,
            IssueUpdateDto model,
            List<IFormFile>? evidence,
            List<int>? removeEvidenceIds,
            [FromServices] ApplicationDbContext db,
            [FromServices] IWebHostEnvironment environment)
        {
            if (id <= 0)
                return NotFound();

            int actorId = CurrentUserId;

            evidence ??= new List<IFormFile>();
            removeEvidenceIds ??= new List<int>();

            var uniqueRemoveIds = removeEvidenceIds
                .Distinct()
                .ToList();

            IssueDto? issue;

            try
            {
                issue = await _issues.GetByIdAsync(id, actorId);
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }

            if (issue == null)
                return NotFound();

            if (issue.ReporterId != actorId)
                return Forbid();

            if (!IsEditable(issue.Status))
            {
                TempData["ErrorMessage"] =
                    "This issue cannot be edited in its current status.";

                return RedirectToAction(
                    nameof(Details),
                    new { id });
            }

            // Load currently active evidence IDs.
            // The service will validate them again
            // within the transaction.
            var currentIds = await db.IssueImages
                .AsNoTracking()
                .Where(x =>
                    x.IssueId == id &&
                    x.IsCurrent &&
                    !x.IsWithdrawn)
                .Select(x => x.Id)
                .ToListAsync();

            if (uniqueRemoveIds.Any(x => !currentIds.Contains(x)))
            {
                ModelState.AddModelError(
                    "removeEvidenceIds",
                    "One or more selected pictures are invalid.");
            }

            int remainingCount =
                currentIds.Count - uniqueRemoveIds.Count;

            int availableSlots =
                Math.Max(0, MaxImages - remainingCount);

            var validated = ValidateUploads(
                evidence, availableSlots);

            if (validated == null)
            {
                ModelState.AddModelError(
                    "evidence",
                    "The report may contain at most five active pictures. " +
                    "New files must be JPEG, PNG or WebP and at most 5 MB.");
            }

            ValidateCoordinates(
                model.Latitude,
                model.Longitude);

            if (!ModelState.IsValid)
            {
                await PrepareEditViewAsync(
                    db, id, model.CategoryId);

                return View(model);
            }

            StagedEvidence? staged = null;

            try
            {
                // STEP 1:
                // Stage files outside wwwroot before
                // starting the database transaction.
                //
                // No database metadata has changed yet.
                staged = await StageEvidenceAsync(
                    environment,
                    id,
                    actorId,
                    validated!);

                // STEP 2:
                // The service will:
                // - validate Resident ownership
                // - check RowVersion
                // - update report information
                // - reset public moderation to Pending
                // - withdraw selected evidence metadata
                // - add newly staged evidence metadata
                // - commit one database transaction
                //
                // This replaces the older pattern where
                // the controller saved evidence separately.
                bool updated = await _issues.UpdateWithEvidenceAsync(
                    id,
                    model,
                    actorId,
                    uniqueRemoveIds,
                    staged.Records);

                if (!updated)
                {
                    DeleteStagedFiles(staged.PhysicalPaths);
                    return NotFound();
                }

                TempData["SuccessMessage"] =
                    "Issue and evidence updated successfully. " +
                    "Public submissions require Admin reapproval.";

                return RedirectToAction(
                    nameof(Details),
                    new { id });
            }
            catch (DbUpdateConcurrencyException)
            {
                if (staged != null)
                    DeleteStagedFiles(staged.PhysicalPaths);

                TempData["ErrorMessage"] =
                    "This report changed while you were editing it. " +
                    "Your changes were not saved. Reload and try again.";

                return RedirectToAction(
                    nameof(Details),
                    new { id });
            }
            catch (ValidationException ex)
            {
                if (staged != null)
                    DeleteStagedFiles(staged.PhysicalPaths);

                ModelState.AddModelError(
                    string.Empty,
                    ex.Message);

                // Clear tracked entities left behind by
                // a failed service transaction before
                // reloading evidence for the Edit view.
                db.ChangeTracker.Clear();

                await PrepareEditViewAsync(
                    db, id, model.CategoryId);

                return View(model);
            }
            catch (UnauthorizedAccessException)
            {
                if (staged != null)
                    DeleteStagedFiles(staged.PhysicalPaths);

                return Forbid();
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is DbUpdateException)
            {
                if (staged != null)
                    DeleteStagedFiles(staged.PhysicalPaths);

                db.ChangeTracker.Clear();

                TempData["ErrorMessage"] =
                    "The issue and evidence update could not be " +
                    "completed. Please try again.";

                return RedirectToAction(
                    nameof(Details),
                    new { id });
            }
        }

        // ==========================================
        // SECURE EVIDENCE VIEWING
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> Evidence(
            int id,
            [FromServices] ApplicationDbContext db,
            [FromServices] IWebHostEnvironment environment,
            [FromServices] IPermissionService permissions)
        {
            if (id <= 0)
                return NotFound();

            var image = await db.IssueImages
                .AsNoTracking()
                .Where(x =>
                    x.Id == id &&
                    x.IsCurrent &&
                    !x.IsWithdrawn)
                .Select(x => new
                {
                    x.IssueId,
                    x.FilePath,
                    x.ContentType
                })
                .SingleOrDefaultAsync();

            if (image == null)
                return NotFound();

            // Do not expose evidence unless the user
            // is authorized to access the issue.
            var issue = await GetAuthorizedIssueAsync(
                image.IssueId,
                CurrentUserId,
                permissions);

            if (issue == null)
                return NotFound();

            // Personal/private reports are
            // restricted to their Resident owner.
            if (issue.IssueType == IssueTypeLookup.PersonalPrivate &&
                issue.ReporterId != CurrentUserId)
            {
                return NotFound();
            }

            string storedName = Path.GetFileName(image.FilePath);

            if (string.IsNullOrWhiteSpace(storedName) ||
                storedName != image.FilePath)
            {
                return NotFound();
            }

            if (image.ContentType != "image/jpeg" &&
                image.ContentType != "image/png" &&
                image.ContentType != "image/webp")
            {
                return NotFound();
            }

            string fullPath = Path.Combine(
                environment.ContentRootPath,
                EvidenceFolder,
                storedName);

            if (!System.IO.File.Exists(fullPath))
                return NotFound();

            Response.Headers["Cache-Control"] =
                "private, no-store, max-age=0";

            Response.Headers["Pragma"] = "no-cache";

            Response.Headers["X-Content-Type-Options"] = "nosniff";

            return PhysicalFile(
                fullPath,
                image.ContentType,
                enableRangeProcessing: false);
        }

        // ==========================================
        // ARCHIVE ISSUE
        // ==========================================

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
                    nameof(Details),
                    new { id });
            }
        }

        // ==========================================
        // AUTHORIZATION HELPER
        // ==========================================

        private async Task<IssueDto?> GetAuthorizedIssueAsync(
            int id,
            int actorId,
            IPermissionService permissions)
        {
            IssueDto? issue;

            try
            {
                issue = await _issues.GetByIdAsync(id, actorId);
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }

            if (issue == null)
                return null;

            if (issue.ReporterId == actorId)
                return issue;

            if (issue.IssueType == IssueTypeLookup.PersonalPrivate)
                return null;

            // Admin access to another Resident's
            // public issue requires moderation permission.
            if (User.IsInRole("Admin"))
            {
                bool canModerate =
                    await permissions.HasPermissionAsync(
                        actorId,
                        PermissionCodes.ModerateIssues);

                return canModerate ? issue : null;
            }

            // The issue service already verifies that
            // Staff are assigned to an approved issue.
            if (User.IsInRole("Staff"))
                return issue;

            return null;
        }

        // ==========================================
        // VALIDATION HELPERS
        // ==========================================

        private static bool IsEditable(byte status)
        {
            return status == IssueStatusLookup.Reported ||
                   status == IssueStatusLookup.NeedsInformation;
        }

        private void ValidateCoordinates(
            decimal? latitude,
            decimal? longitude)
        {
            if (latitude.HasValue != longitude.HasValue)
            {
                ModelState.AddModelError(
                    "Latitude",
                    "Latitude and longitude must be provided together.");
            }

            if (latitude.HasValue &&
                (latitude.Value < -90 || latitude.Value > 90))
            {
                ModelState.AddModelError(
                    "Latitude",
                    "Latitude must be between -90 and 90.");
            }

            if (longitude.HasValue &&
                (longitude.Value < -180 || longitude.Value > 180))
            {
                ModelState.AddModelError(
                    "Longitude",
                    "Longitude must be between -180 and 180.");
            }
        }

        private static List<
            (IFormFile File, string Extension)>?
            ValidateUploads(
                List<IFormFile> files,
                int allowedCount)
        {
            if (files.Count > allowedCount)
                return null;

            var result = new List<
                (IFormFile File, string Extension)>();

            foreach (var file in files)
            {
                string? extension = DetectExtension(file);

                if (extension == null)
                    return null;

                result.Add((file, extension));
            }

            return result;
        }

        internal static string? DetectExtension(IFormFile file)
        {
            if (file.Length < 12 ||
                file.Length > MaxImageSize)
            {
                return null;
            }

            try
            {
                using var stream = file.OpenReadStream();

                byte[] header = new byte[12];
                int totalRead = 0;

                while (totalRead < header.Length)
                {
                    int read = stream.Read(
                        header,
                        totalRead,
                        header.Length - totalRead);

                    if (read == 0)
                        break;

                    totalRead += read;
                }

                if (totalRead < 12)
                    return null;

                // JPEG signature
                if (header[0] == 0xFF &&
                    header[1] == 0xD8 &&
                    header[2] == 0xFF)
                {
                    return ".jpg";
                }

                // PNG signature
                byte[] png =
                {
                    137, 80, 78, 71, 13, 10, 26, 10
                };

                if (header.Take(8).SequenceEqual(png))
                    return ".png";

                // WebP signature
                bool riff =
                    header[0] == 'R' &&
                    header[1] == 'I' &&
                    header[2] == 'F' &&
                    header[3] == 'F';

                bool webp =
                    header[8] == 'W' &&
                    header[9] == 'E' &&
                    header[10] == 'B' &&
                    header[11] == 'P';

                return riff && webp ? ".webp" : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        // ==========================================
        // STAGED EVIDENCE STORAGE
        // ==========================================

        private sealed class StagedEvidence
        {
            public List<IssueImage> Records { get; } = new();

            public List<string> PhysicalPaths { get; } = new();
        }

        private static async Task<StagedEvidence> StageEvidenceAsync(
            IWebHostEnvironment environment,
            int issueId,
            int actorId,
            List<(IFormFile File, string Extension)> files)
        {
            var staged = new StagedEvidence();

            if (files.Count == 0)
                return staged;

            string folder = Path.Combine(
                environment.ContentRootPath,
                EvidenceFolder);

            Directory.CreateDirectory(folder);

            try
            {
                foreach (var item in files)
                {
                    string storedName =
                        Guid.NewGuid().ToString("N") +
                        item.Extension;

                    string fullPath = Path.Combine(
                        folder, storedName);

                    // Record the intended file before
                    // writing so partially copied files
                    // can also be deleted on failure.
                    staged.PhysicalPaths.Add(fullPath);

                    await using (var destination = new FileStream(
                        fullPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        await item.File.CopyToAsync(destination);
                    }

                    string originalName =
                        Path.GetFileName(item.File.FileName);

                    if (string.IsNullOrWhiteSpace(originalName))
                        originalName = "Issue evidence";

                    if (originalName.Length > 255)
                        originalName = originalName[..255];

                    string contentType = item.Extension switch
                    {
                        ".jpg" => "image/jpeg",
                        ".png" => "image/png",
                        ".webp" => "image/webp",
                        _ => "application/octet-stream"
                    };

                    staged.Records.Add(new IssueImage
                    {
                        IssueId = issueId,
                        UploadedById = actorId,
                        FileName = originalName,
                        FilePath = storedName,
                        ContentType = contentType,
                        FileSize = item.File.Length,
                        CreatedAt = DateTime.UtcNow,

                        IsCurrent = true,
                        IsWithdrawn = false,
                        WithdrawnAt = null,
                        WithdrawnById = null,

                        // The service assigns the next
                        // revision inside its transaction.
                        RevisionNumber = 1
                    });
                }

                return staged;
            }
            catch
            {
                DeleteStagedFiles(staged.PhysicalPaths);
                throw;
            }
        }

        private static void DeleteStagedFiles(
            IEnumerable<string> paths)
        {
            foreach (string path in paths)
            {
                try
                {
                    if (System.IO.File.Exists(path))
                        System.IO.File.Delete(path);
                }
                catch (IOException)
                {
                    // Cleanup failures should be logged
                    // by a production monitoring service.
                }
                catch (UnauthorizedAccessException)
                {
                    // Avoid exposing storage locations.
                }
            }
        }

        // ==========================================
        // EDIT VIEW HELPERS
        // ==========================================

        private async Task PrepareEditViewAsync(
            ApplicationDbContext db,
            int issueId,
            int? categoryId)
        {
            ViewBag.IssueId = issueId;

            await LoadEditEvidenceAsync(db, issueId);
            await LoadCategoriesAsync(categoryId);
        }

        private async Task LoadEditEvidenceAsync(
            ApplicationDbContext db,
            int issueId)
        {
            ViewBag.ExistingEvidence =
                await db.IssueImages
                    .AsNoTracking()
                    .Where(x =>
                        x.IssueId == issueId &&
                        x.IsCurrent &&
                        !x.IsWithdrawn)
                    .OrderBy(x => x.Id)
                    .Select(x => new IssueEvidenceViewModel
                    {
                        Id = x.Id,
                        FileName = x.FileName
                    })
                    .ToListAsync();
        }

        private async Task LoadCategoriesAsync(
            int? selectedCategoryId = null)
        {
            var categories =
                await _categories.GetActiveAsync();

            ViewBag.Categories = new SelectList(
                categories,
                "Id",
                "Name",
                selectedCategoryId);
        }
    }
}
