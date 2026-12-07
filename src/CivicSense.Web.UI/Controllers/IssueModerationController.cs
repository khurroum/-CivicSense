
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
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
        private readonly ApplicationDbContext _db;

        public IssueModerationController(
            IIssueModerationService moderation,
            ApplicationDbContext db)
        {
            _moderation = moderation;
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

        // ==========================================
        // PENDING PUBLIC ISSUE APPROVALS
        // ==========================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Pending()
        {
            // The moderation service validates access
            // to the pending approval queue.
            var items = await _moderation.GetPendingAsync(
                CurrentUserId);

            var issueIds = items
                .Select(x => x.IssueId)
                .Distinct()
                .ToList();

            var evidenceByIssue =
                new Dictionary<int, List<int>>();

            var coordinatesByIssue =
                new Dictionary<int, (
                    decimal Latitude,
                    decimal Longitude)>();

            if (issueIds.Count > 0)
            {
                // Only ACTIVE evidence belonging to
                // pending, non-archived Public Civic issues.
                //
                // Withdrawn images remain in the database
                // for audit purposes but must not appear
                // in the Admin's current evidence gallery.
                var evidence = await _db.IssueImages
                    .AsNoTracking()
                    .Where(x =>
                        issueIds.Contains(x.IssueId) &&
                        x.IsCurrent &&
                        !x.IsWithdrawn &&
                        x.Issue.IssueType ==
                            IssueTypeLookup.PublicCivic &&
                        x.Issue.ModerationStatus ==
                            IssueModerationStatusLookup.Pending &&
                        !x.Issue.IsArchived)
                    .OrderBy(x => x.Id)
                    .Select(x => new
                    {
                        x.Id,
                        x.IssueId
                    })
                    .ToListAsync();

                evidenceByIssue = evidence
                    .GroupBy(x => x.IssueId)
                    .ToDictionary(
                        group => group.Key,
                        group => group
                            .Select(x => x.Id)
                            .ToList());

                // Read coordinates only for issues
                // in the authorized pending queue.
                var locations = await _db.Issues
                    .AsNoTracking()
                    .Where(x =>
                        issueIds.Contains(x.Id) &&
                        x.IssueType ==
                            IssueTypeLookup.PublicCivic &&
                        x.ModerationStatus ==
                            IssueModerationStatusLookup.Pending &&
                        !x.IsArchived &&
                        x.Latitude.HasValue &&
                        x.Longitude.HasValue)
                    .Select(x => new
                    {
                        x.Id,
                        x.Latitude,
                        x.Longitude
                    })
                    .ToListAsync();

                foreach (var location in locations)
                {
                    if (!location.Latitude.HasValue ||
                        !location.Longitude.HasValue)
                    {
                        continue;
                    }

                    coordinatesByIssue[location.Id] =
                    (
                        location.Latitude.Value,
                        location.Longitude.Value
                    );
                }
            }

            // Keep the same ViewData keys expected by
            // the existing Pending.cshtml gallery.
            ViewData["EvidenceByIssue"] =
                evidenceByIssue;

            ViewData["CoordinatesByIssue"] =
                coordinatesByIssue;

            return View(items);
        }

        // ==========================================
        // MY MODERATION HISTORY
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> Mine()
        {
            var items = await _moderation.GetMineAsync(
                CurrentUserId);

            return View(items);
        }

        // ==========================================
        // APPROVE ISSUE
        // ==========================================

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
                    id,
                    CurrentUserId,
                    rowVersion);

                TempData["SuccessMessage"] =
                    "Issue approved and sent to the review queue.";
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] =
                    ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "This submission was changed by another user. " +
                    "Review the latest version before approving.";
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Pending));
        }

        // ==========================================
        // REJECT ISSUE
        // ==========================================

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
                    id,
                    CurrentUserId,
                    rowVersion,
                    reason);

                TempData["SuccessMessage"] =
                    "Submission rejected and Reporter notified.";
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] =
                    ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "This submission was changed by another user. " +
                    "Review the latest version before rejecting.";
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Pending));
        }
    }
}
