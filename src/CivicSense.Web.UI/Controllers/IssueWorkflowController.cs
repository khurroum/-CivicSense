using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public class IssueWorkflowController : Controller
    {
        private readonly IIssueWorkflowService _workflow;
        private readonly IIssueVerificationService _verification;

        public IssueWorkflowController(
            IIssueWorkflowService workflow,
            IIssueVerificationService verification)
        {
            _workflow = workflow;
            _verification = verification;
        }

        private int CurrentUserId
        {
            get
            {
                string? value = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!int.TryParse(value, out int userId) || userId <= 0)
                    throw new UnauthorizedAccessException("Invalid authentication session.");
                return userId;
            }
        }

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AdminQueue()
        {
            return View(await _workflow.GetAdminQueueAsync(CurrentUserId));
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Review(int id)
        {
            return await RunCommandAsync(
                () => _workflow.ReviewAsync(id, CurrentUserId),
                "Issue moved to Under Review.", nameof(AdminQueue));
        }

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Assign(
            int id,
            [FromServices] IWorkQueueService workQueue)
        {
            if (id <= 0) return NotFound();

            var queue = await _workflow.GetAdminQueueAsync(CurrentUserId);
            var issue = queue.FirstOrDefault(x => x.IssueId == id &&
                x.Status == IssueStatusLookup.UnderReview);

            if (issue == null)
            {
                TempData["ErrorMessage"] = "Only issues under review can be assigned.";
                return RedirectToAction(nameof(AdminQueue));
            }

            var staff = await _workflow.GetActiveStaffAsync(CurrentUserId);

            var jobs = (await workQueue.GetStaffQueuesAsync(
                    staff.Select(x => x.Id).ToArray()))
                .ToLookup(x => x.WorkerId);

            // The staff member with the least open work first.
            ViewBag.StaffOptions = staff
                .OrderBy(x => jobs[x.Id].Count())
                .ThenBy(x => x.FullName)
                .Select(x => new SelectListItem(
                    $"{x.FullName} ({jobs[x.Id].Count()} active)",
                    x.Id.ToString()))
                .ToList();

            return View(issue);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Assign(int id, int staffId)
        {
            if (id <= 0) return NotFound();
            if (staffId <= 0)
            {
                TempData["ErrorMessage"] = "Please select a Staff member.";
                return RedirectToAction(nameof(Assign), new { id });
            }
            return await RunCommandAsync(
                () => _workflow.AssignAsync(id, staffId, CurrentUserId),
                "Issue assigned successfully.", nameof(AdminQueue));
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(int id, string reason)
        {
            return await RunCommandAsync(
                () => _workflow.RejectAsync(id, CurrentUserId, reason),
                "Issue rejected successfully.", nameof(AdminQueue));
        }

        [HttpGet]
        [Authorize(Roles = "Staff")]
        public async Task<IActionResult> MyAssignments()
        {
            return View(await _workflow.GetMyAssignmentsAsync(CurrentUserId));
        }

        [HttpPost]
        [Authorize(Roles = "Staff")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> StartWork(int id)
        {
            return await RunCommandAsync(
                () => _workflow.StartWorkAsync(id, CurrentUserId),
                "Work started successfully.", nameof(MyAssignments));
        }

        [HttpPost]
        [Authorize(Roles = "Staff")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Resolve(int id)
        {
            return await RunCommandAsync(
                () => _workflow.ResolveAsync(id, CurrentUserId),
                "Issue marked as resolved. The reporter will now verify the work.",
                nameof(MyAssignments));
        }

        // The person who reported the issue checks the finished work.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(30 * 1024 * 1024)]
        public async Task<IActionResult> VerifyCompletion(
            int id, VerifyCompletionDto model, IFormFile? photo,
            [FromServices] IWebHostEnvironment environment)
        {
            if (id <= 0) return NotFound();

            try
            {
                await RunCommandAsync(
                    () => VerifyWithPhotoAsync(id, model, photo, environment),
                    model.IsComplete == true
                        ? "Thank you. The issue is now complete."
                        : "Thank you. An administrator will check your answer.",
                    nameof(MyAssignments));
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }

            return RedirectToAction("Details", "Issue", new { id }, "verification");
        }

        // The picture is optional and only used for "not complete".
        private async Task VerifyWithPhotoAsync(
            int id, VerifyCompletionDto model, IFormFile? photo,
            IWebHostEnvironment environment)
        {
            if (photo == null || model.IsComplete != false)
            {
                await _verification.VerifyAsync(id, CurrentUserId, model);
                return;
            }

            string extension = IssueController.DetectExtension(photo)
                ?? throw new ValidationException(
                    "Choose a JPEG, PNG or WebP picture, up to 5 MB.");

            string folder = Path.Combine(
                environment.ContentRootPath, IssueController.EvidenceFolder);
            string storedName = Guid.NewGuid().ToString("N") + extension;
            string fullPath = Path.Combine(folder, storedName);

            try
            {
                Directory.CreateDirectory(folder);

                await using (var file = new FileStream(
                    fullPath, FileMode.CreateNew, FileAccess.Write))
                {
                    await photo.CopyToAsync(file);
                }

                await _verification.VerifyAsync(
                    id, CurrentUserId, model, storedName);
            }
            catch (Exception ex)
            {
                // Do not keep a picture without its review.
                try { System.IO.File.Delete(fullPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }

                if (ex is IOException)
                {
                    throw new ValidationException(
                        "The picture could not be saved. Please try again.");
                }

                throw;
            }
        }

        [HttpGet]
        public async Task<IActionResult> ReviewPhoto(
            int id, [FromServices] IWebHostEnvironment environment)
        {
            string? name;

            try
            {
                name = await _verification.GetPhotoAsync(id, CurrentUserId);
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }

            if (name == null || name != Path.GetFileName(name))
                return NotFound();

            string fullPath = Path.Combine(
                environment.ContentRootPath,
                IssueController.EvidenceFolder, name);

            if (!System.IO.File.Exists(fullPath))
                return NotFound();

            Response.Headers["Cache-Control"] = "private, no-store, max-age=0";
            Response.Headers["X-Content-Type-Options"] = "nosniff";

            return PhysicalFile(fullPath, Path.GetExtension(name) switch
            {
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "image/jpeg"
            });
        }

        // The administrator decides after the reporter said "not complete".
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DecideCompletion(
            int id, bool? complete, string? note)
        {
            if (id <= 0) return NotFound();
            if (complete == null)
            {
                TempData["ErrorMessage"] = "Please choose a decision.";
                return RedirectToAction(nameof(AdminQueue));
            }

            // Private issues are decided in Private Service Review.
            try
            {
                if ((await _verification.GetAsync(id, CurrentUserId)).IsPrivate)
                    return NotFound();
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
            return await RunCommandAsync(
                () => _verification.DecideAsync(id, CurrentUserId, complete.Value, note),
                complete.Value
                    ? "Issue confirmed as complete."
                    : "Issue sent back for more work.",
                nameof(AdminQueue));
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Staff")]
        public async Task<IActionResult> History(int id)
        {
            if (id <= 0) return NotFound();
            var history = await _workflow.GetHistoryAsync(id, CurrentUserId);
            ViewBag.IssueId = id;
            return View(history);
        }

        private async Task<IActionResult> RunCommandAsync(
            Func<Task> operation, string successMessage, string redirectAction)
        {
            try
            {
                await operation();
                TempData["SuccessMessage"] = successMessage;
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] = "Another request changed this issue. Refresh the page and try again.";
            }
            catch (DbUpdateException ex) when (IsUniqueConflict(ex))
            {
                TempData["ErrorMessage"] = "A conflicting database record already exists. Refresh and try again.";
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "The requested issue was not found.";
            }
            return RedirectToAction(redirectAction);
        }

        private static bool IsUniqueConflict(DbUpdateException exception)
        {
            return exception.InnerException is SqlException sql &&
                (sql.Number == 2601 || sql.Number == 2627);
        }
    }
}
