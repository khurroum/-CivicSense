
using System;
using System.Collections.Generic;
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
    public sealed class ServiceRequestController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IServiceRequestService _requests;
        private readonly IPermissionService _permissions;

        public ServiceRequestController(
            ApplicationDbContext db,
            IServiceRequestService requests,
            IPermissionService permissions)
        {
            _db = db;
            _requests = requests;
            _permissions = permissions;
        }

        private int ActorId
        {
            get
            {
                string? raw = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!int.TryParse(raw, out int id) || id <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        // ======================================
        // SERVICE REQUEST LIST
        // ======================================

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            int actorId = ActorId;

            bool canView =
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesViewOwn);

            bool canProcess =
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesProcess);

            if (!canView && !canProcess)
                return Forbid();

            int? providerId = null;

            if (canProcess)
            {
                providerId = await ProviderEligibility
                    .Eligible(_db)
                    .AsNoTracking()
                    .Where(x => x.UserId == actorId)
                    .Select(x => (int?)x.Id)
                    .FirstOrDefaultAsync();
            }

            var requests = await _db.ServiceRequests
                .AsNoTracking()
                .Include(x => x.ServiceProvider)
                .Where(x =>
                    (canView && x.UserId == actorId) ||
                    (providerId.HasValue &&
                     x.ServiceProviderId ==
                        providerId.Value))
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync();

            ViewBag.ProviderId = providerId;

            return View(requests);
        }

        // ======================================
        // DIRECT BOOKING IS DISABLED
        // ======================================

        [HttpGet]
        public IActionResult Create(
            int providerId = 0,
            int? issueId = null)
        {
            TempData["InfoMessage"] =
                "Select a service category when creating " +
                "a private issue. An Admin assigns " +
                "a matching verified provider.";

            return RedirectToAction(
                "MyIssues",
                "PrivateService");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create()
        {
            return Forbid();
        }

        // ======================================
        // PRIVATE REQUEST DETAILS
        // ======================================

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            if (id <= 0)
                return NotFound();

            int actorId = ActorId;

            var request = await _db.ServiceRequests
                .AsNoTracking()
                .Include(x => x.ServiceProvider)
                .Include(x => x.Quotation)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (request == null)
                return NotFound();

            bool canView =
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesViewOwn);

            bool canProcess =
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesProcess);

            bool customer =
                canView && request.UserId == actorId;

            bool provider =
                canProcess &&
                request.ServiceProvider.UserId == actorId &&
                await ProviderEligibility
                    .IsEligibleProviderAsync(
                        _db, request.ServiceProviderId);

            if (!customer && !provider)
                return NotFound();

            ViewBag.IsCustomer = customer;
            ViewBag.IsProvider = provider;

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(request);
        }

        // ======================================
        // UPDATE REQUEST STATUS
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(
            int id,
            byte newStatus)
        {
            if (id <= 0)
                return NotFound();

            int actorId = ActorId;

            var request = await _db.ServiceRequests
                .Include(x => x.ServiceProvider)
                .Include(x => x.Quotation)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (request == null)
                return NotFound();

            bool canView =
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesViewOwn);

            bool canProcess =
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesProcess);

            bool customer =
                canView && request.UserId == actorId;

            bool provider =
                canProcess &&
                request.ServiceProvider.UserId == actorId &&
                await ProviderEligibility
                    .IsEligibleProviderAsync(
                        _db, request.ServiceProviderId);

            if (!customer && !provider)
                return NotFound();

            if (customer && !provider &&
                (request.Status !=
                    ServiceRequestStatusLookup.Pending ||
                 newStatus !=
                    ServiceRequestStatusLookup.Cancelled))
            {
                return Forbid();
            }

            // A provider cannot enter InProgress until
            // the Resident accepts the quotation.
            if (newStatus ==
                    ServiceRequestStatusLookup.InProgress &&
                request.Status ==
                    ServiceRequestStatusLookup.Accepted)
            {
                if (!provider)
                    return Forbid();

                if (request.Quotation == null ||
                    request.Quotation.Status !=
                        ServiceQuotation.Accepted)
                {
                    TempData["ErrorMessage"] =
                        "You must submit a quotation " +
                        "and obtain Resident approval " +
                        "before starting work.";

                    return RedirectToAction(
                        nameof(Details),
                        new { id });
                }
            }

            try
            {
                await _requests.UpdateStatusAsync(
                    id, actorId, newStatus);

                TempData["SuccessMessage"] =
                    "Service request status updated.";
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "This request changed. Reload and retry.";
            }

            return RedirectToAction(
                nameof(Details), new { id });
        }
    }
}
