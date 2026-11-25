using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public class IssueModerationController : Controller
    {
        private readonly IIssueModerationService _moderation;

        public IssueModerationController(
            IIssueModerationService moderation)
        {
            _moderation = moderation;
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

        // GET: /IssueModeration/Pending
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Pending()
        {
            var items = await _moderation.GetPendingAsync(
                CurrentUserId);

            return View(items);
        }

        // GET: /IssueModeration/Mine
        [HttpGet]
        public async Task<IActionResult> Mine()
        {
            var items = await _moderation.GetMineAsync(
                CurrentUserId);

            return View(items);
        }

        // POST: /IssueModeration/Approve/5
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(
            int id,
            string rowVersion)
        {
            try
            {
                await _moderation.ApproveAsync(
                    id, CurrentUserId, rowVersion);

                TempData["SuccessMessage"] =
                    "Issue approved and sent to the review queue.";
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "This submission changed. " +
                    "Review the latest version.";
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Pending));
        }

        // POST: /IssueModeration/Reject/5
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(
            int id,
            string rowVersion,
            string reason)
        {
            try
            {
                await _moderation.RejectAsync(
                    id, CurrentUserId, rowVersion, reason);

                TempData["SuccessMessage"] =
                    "Submission rejected and Reporter notified.";
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "This submission changed. " +
                    "Review the latest version.";
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Pending));
        }
    }
}