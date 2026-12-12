
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize(Roles = "Resident")]
    public sealed class QuotationController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;

        public QuotationController(
            ApplicationDbContext db,
            IPermissionService permissions)
        {
            _db = db;
            _permissions = permissions;
        }

        private int ActorId
        {
            get
            {
                string? value = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!int.TryParse(value, out int id) ||
                    id <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        // ======================================
        // QUOTATION DETAILS
        // ======================================

        [HttpGet]
        public async Task<IActionResult> Details(int requestId)
        {
            var request = await LoadRequestAsync(requestId);

            if (request == null)
                return NotFound();

            int actorId = ActorId;

            bool isCustomer = request.UserId == actorId;

            bool isProvider = await IsProviderAsync(request);

            if (!isCustomer && !isProvider)
                return NotFound();

            if (isCustomer &&
                !await AllowedAsync(
                    PermissionCodes.ServicesViewOwn))
            {
                return Forbid();
            }

            ViewBag.IsCustomer = isCustomer;
            ViewBag.IsProvider = isProvider;

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(request);
        }

        // ======================================
        // PROVIDER: PROPOSE OR REVISE QUOTE
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Propose(
            int requestId,
            decimal amount,
            string? notes)
        {
            var request = await LoadRequestAsync(requestId);

            if (request == null)
                return NotFound();

            if (!await IsProviderAsync(request))
                return Forbid();

            if (request.Status !=
                ServiceRequestStatusLookup.Accepted)
            {
                TempData["ErrorMessage"] =
                    "The request must be accepted before " +
                    "you submit a quotation.";

                return RedirectToAction(
                    nameof(Details), new { requestId });
            }

            if (amount < 0 || amount > 10000000m)
            {
                TempData["ErrorMessage"] =
                    "Enter an amount between ৳0 and " +
                    "৳10,000,000.";

                return RedirectToAction(
                    nameof(Details), new { requestId });
            }

            notes = notes?.Trim();

            if (notes?.Length > 1000)
            {
                TempData["ErrorMessage"] =
                    "Quotation notes cannot exceed " +
                    "1,000 characters.";

                return RedirectToAction(
                    nameof(Details), new { requestId });
            }

            var quote = request.Quotation;
            DateTime now = DateTime.UtcNow;

            if (quote == null)
            {
                quote = new ServiceQuotation
                {
                    ServiceRequestId = request.Id,
                    Amount = amount,
                    Notes = notes,
                    Status = ServiceQuotation.Proposed,
                    Revision = 1,
                    ProposedAt = now
                };

                _db.Set<ServiceQuotation>().Add(quote);
            }
            else if (quote.Status == ServiceQuotation.Declined)
            {
                quote.Amount = amount;
                quote.Notes = notes;
                quote.Status = ServiceQuotation.Proposed;
                quote.Revision++;
                quote.ProposedAt = now;
                quote.RespondedAt = null;
            }
            else
            {
                TempData["ErrorMessage"] =
                    "This quotation is awaiting a response " +
                    "or has already been accepted.";

                return RedirectToAction(
                    nameof(Details), new { requestId });
            }

            request.EstimatedCost = amount;
            request.UpdatedAt = now;

            _db.Notifications.Add(new Notification
            {
                UserId = request.UserId,
                IssueId = request.IssueId,
                Title = "Service quotation received",
                Message =
                    "Your assigned provider submitted " +
                    "a quotation of ৳" +
                    amount.ToString("N2") +
                    ". Review and approve or decline it.",
                NotificationType = "PrivateQuoteProposed",
                CreatedAt = now
            });

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(
                    "The quotation changed. Reload and retry.");
            }
            catch (DbUpdateException)
            {
                return Conflict(
                    "The quotation could not be saved. " +
                    "Check whether one already exists.");
            }

            TempData["SuccessMessage"] =
                "Quotation submitted to the Resident.";

            return RedirectToAction(
                nameof(Details), new { requestId });
        }

        // ======================================
        // RESIDENT: ACCEPT OR DECLINE
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Respond(
            int requestId,
            bool accepted)
        {
            var request = await LoadRequestAsync(requestId);

            if (request == null)
                return NotFound();

            if (request.UserId != ActorId)
                return NotFound();

            if (!await AllowedAsync(
                PermissionCodes.ServicesViewOwn))
            {
                return Forbid();
            }

            if (request.Status !=
                ServiceRequestStatusLookup.Accepted ||
                request.Quotation == null ||
                request.Quotation.Status !=
                    ServiceQuotation.Proposed)
            {
                TempData["ErrorMessage"] =
                    "This quotation is no longer awaiting " +
                    "your response.";

                return RedirectToAction(
                    nameof(Details), new { requestId });
            }

            DateTime now = DateTime.UtcNow;

            request.Quotation.Status = accepted
                ? ServiceQuotation.Accepted
                : ServiceQuotation.Declined;

            request.Quotation.RespondedAt = now;
            request.UpdatedAt = now;

            _db.Notifications.Add(new Notification
            {
                UserId = request.ServiceProvider.UserId,
                IssueId = null,
                Title = accepted
                    ? "Quotation accepted"
                    : "Quotation declined",
                Message = accepted
                    ? "The Resident accepted your quotation. " +
                      "You may now start the assigned work."
                    : "The Resident declined your quotation. " +
                      "You may submit a revised quotation.",
                NotificationType = accepted
                    ? "PrivateQuoteAccepted"
                    : "PrivateQuoteDeclined",
                CreatedAt = now
            });

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(
                    "The quotation was updated elsewhere. " +
                    "Reload before responding.");
            }

            TempData["SuccessMessage"] = accepted
                ? "Quotation accepted. The provider can start work."
                : "Quotation declined. The provider may revise it.";

            return RedirectToAction(
                nameof(Details), new { requestId });
        }

        // ======================================
        // SHARED SECURITY HELPERS
        // ======================================

        private Task<ServiceRequest?> LoadRequestAsync(
            int requestId)
        {
            if (requestId <= 0)
            {
                return Task.FromResult<ServiceRequest?>(null);
            }

            return _db.ServiceRequests
                .Include(x => x.ServiceProvider)
                .Include(x => x.Quotation)
                .FirstOrDefaultAsync(x => x.Id == requestId);
        }

        private Task<bool> AllowedAsync(string code)
        {
            return _permissions.HasPermissionAsync(
                ActorId, code);
        }

        private async Task<bool> IsProviderAsync(
            ServiceRequest request)
        {
            if (request.ServiceProvider.UserId != ActorId)
                return false;

            bool eligible =
                await ProviderEligibility.IsEligibleProviderAsync(
                    _db, request.ServiceProviderId);

            bool permitted =
                await AllowedAsync(
                    PermissionCodes.ServicesProcess);

            return eligible && permitted;
        }
    }
}
