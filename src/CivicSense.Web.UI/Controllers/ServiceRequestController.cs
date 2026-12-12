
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
                var raw = User.FindFirstValue(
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

        // ======================================
        // REQUEST LIST
        // ======================================

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            int actorId = ActorId;

            if (!await _permissions.HasPermissionAsync(
                actorId, PermissionCodes.ServicesViewOwn))
            {
                return Forbid();
            }

            int? providerId = await ProviderEligibility
                .Eligible(_db)
                .AsNoTracking()
                .Where(p => p.UserId == actorId)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync();

            // Provider processing permission may be
            // denied independently of the provider role.
            if (providerId.HasValue &&
                !await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesProcess))
            {
                providerId = null;
            }

            var requests = await _db.ServiceRequests
                .AsNoTracking()
                .Include(r => r.ServiceProvider)
                .Where(r =>
                    r.UserId == actorId ||
                    (providerId.HasValue &&
                     r.ServiceProviderId ==
                         providerId.Value))
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            ViewBag.ProviderId = providerId;

            return View(requests);
        }

        // ======================================
        // DIRECT PROVIDER BOOKING DISABLED
        // ======================================

        [HttpGet]
        public IActionResult Create(
            int providerId = 0,
            int? issueId = null)
        {
            TempData["InfoMessage"] =
                "Create a private issue and select " +
                "the service category. An Admin will " +
                "assign an eligible provider.";

            return RedirectToAction(
                "MyIssues", "PrivateService");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create()
        {
            // Old direct-booking submissions are blocked.
            return Forbid();
        }

        // ======================================
        // REQUEST DETAILS
        // ======================================

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            if (id <= 0)
            {
                return NotFound();
            }

            int actorId = ActorId;

            var request = await _db.ServiceRequests
                .AsNoTracking()
                .Include(r => r.ServiceProvider)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (request == null)
            {
                return NotFound();
            }

            bool isCustomer =
                request.UserId == actorId;

            bool isProvider =
                request.ServiceProvider.UserId == actorId &&
                await ProviderEligibility.IsEligibleProviderAsync(
                    _db, request.ServiceProviderId) &&
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesProcess);

            // Hide the existence of private requests
            // from unrelated accounts.
            if (!isCustomer && !isProvider)
            {
                return NotFound();
            }

            if (!await _permissions.HasPermissionAsync(
                actorId,
                PermissionCodes.ServicesViewOwn))
            {
                return Forbid();
            }

            ViewBag.IsCustomer = isCustomer;
            ViewBag.IsProvider = isProvider;

            return View(request);
        }

        // ======================================
        // CUSTOMER / PROVIDER STATUS ACTIONS
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(
            int id,
            byte newStatus)
        {
            if (id <= 0)
            {
                return NotFound();
            }

            int actorId = ActorId;

            var request = await _db.ServiceRequests
                .AsNoTracking()
                .Include(r => r.ServiceProvider)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (request == null)
            {
                return NotFound();
            }

            bool customer =
                request.UserId == actorId;

            bool provider =
                request.ServiceProvider.UserId == actorId &&
                await ProviderEligibility.IsEligibleProviderAsync(
                    _db, request.ServiceProviderId) &&
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesProcess);

            if (!customer && !provider)
            {
                return NotFound();
            }

            if (!await _permissions.HasPermissionAsync(
                actorId,
                PermissionCodes.ServicesViewOwn))
            {
                return Forbid();
            }

            // Customers may only cancel pending requests.
            if (customer && !provider &&
                (request.Status !=
                    ServiceRequestStatusLookup.Pending ||
                 newStatus !=
                    ServiceRequestStatusLookup.Cancelled))
            {
                return Forbid();
            }

            try
            {
                // Additional ownership and state-transition
                // validation still runs in the service.
                await _requests.UpdateStatusAsync(
                    id, actorId, newStatus);

                TempData["SuccessMessage"] =
                    "Service request updated successfully.";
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
                    "This request changed. " +
                    "Please review its latest status.";
            }

            return RedirectToAction(
                nameof(Details), new { id });
        }
    }
}
