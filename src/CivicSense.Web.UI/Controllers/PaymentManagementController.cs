
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Implementation;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    public sealed class PaymentDetailsPage
    {
        public ServiceRequest Request { get; set; } = null!;

        public List<PaymentTransaction> Transactions
        { get; set; } = new();

        public bool IsCustomer { get; set; }
        public bool IsProvider { get; set; }
        public bool IsAdmin { get; set; }

        // The resident can pay this request online now.
        public bool CanPayOnline { get; set; }

        // An online payment was started but not confirmed yet.
        public bool IsPaymentOpen { get; set; }

        public bool IsSandbox { get; set; }
    }

    [Authorize]
    public sealed class PaymentManagementController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;
        private readonly SslCommerzSettings _online;

        public PaymentManagementController(
            ApplicationDbContext db,
            IPermissionService permissions,
            SslCommerzSettings online)
        {
            _db = db;
            _permissions = permissions;
            _online = online;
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

        private async Task<bool> ActiveAccountAsync()
        {
            int actorId = ActorId;

            return await _db.Users
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == actorId &&
                    x.IsActive);
        }

        // ========================================
        // PAYMENT HISTORY FOR A SERVICE REQUEST
        // ========================================

        [HttpGet]
        public async Task<IActionResult> Details(int requestId)
        {
            if (requestId <= 0)
                return NotFound();

            if (!await ActiveAccountAsync())
                return Forbid();

            var request = await _db.ServiceRequests
                .AsNoTracking()
                .Include(x => x.ServiceProvider)
                .Include(x => x.Quotation)
                .FirstOrDefaultAsync(x => x.Id == requestId);

            if (request == null)
                return NotFound();

            int actorId = ActorId;

            bool admin = User.IsInRole("Admin");

            bool customer =
                User.IsInRole("Resident") &&
                request.UserId == actorId &&
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesViewOwn);

            bool provider =
                User.IsInRole("Resident") &&
                request.ServiceProvider.UserId == actorId &&
                await _permissions.HasPermissionAsync(
                    actorId,
                    PermissionCodes.ServicesProcess) &&
                await ProviderEligibility
                    .IsEligibleProviderAsync(
                        _db,
                        request.ServiceProviderId);

            if (!admin && !customer && !provider)
                return NotFound();

            var payments = await _db.PaymentTransactions
                .AsNoTracking()
                .Where(x =>
                    x.ServiceRequestId == requestId)
                .OrderByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id)
                .ToListAsync();

            var model = new PaymentDetailsPage
            {
                Request = request,
                Transactions = payments,
                IsCustomer = customer,
                IsProvider = provider,
                IsAdmin = admin,
                CanPayOnline =
                    customer &&
                    _online.IsConfigured &&
                    OnlinePaymentService.IsPayable(request) &&
                    request.Quotation!.Amount is
                        >= OnlinePaymentService.MinAmount and
                        <= OnlinePaymentService.MaxAmount &&
                    !payments.Any(x =>
                        x.Status == PaymentStatusLookup.Pending ||
                        x.Status == PaymentStatusLookup.Completed),
                IsPaymentOpen = payments.Any(x =>
                    x.PaymentMethod == OnlinePaymentService.Method &&
                    x.Status == PaymentStatusLookup.Processing),
                IsSandbox = _online.Sandbox
            };

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(model);
        }

        // ========================================
        // ADMIN: PAYMENT MONITORING
        // ========================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Index()
        {
            if (!await ActiveAccountAsync())
                return Forbid();

            var payments = await _db.PaymentTransactions
                .AsNoTracking()
                .Include(x => x.ServiceRequest)
                    .ThenInclude(x => x.User)
                .Include(x => x.ServiceRequest)
                    .ThenInclude(x => x.ServiceProvider)
                .OrderByDescending(x => x.CreatedAt)
                .Take(200)
                .ToListAsync();

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(payments);
        }
    }
}
