using System;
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

namespace CivicSense.Web.UI.Controllers;

[Authorize(Roles = "Resident")]
public sealed class ResidentPaymentsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IPermissionService _permissions;

    public ResidentPaymentsController(
        ApplicationDbContext db,
        IPermissionService permissions)
    {
        _db = db;
        _permissions = permissions;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        if (!int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out int actorId) || actorId <= 0)
            return Forbid();

        if (!await _db.Users.AsNoTracking()
                .AnyAsync(x => x.Id == actorId && x.IsActive))
            return Forbid();

        bool own = await _permissions.HasPermissionAsync(
            actorId, PermissionCodes.ServicesViewOwn);

        bool process = await _permissions.HasPermissionAsync(
            actorId, PermissionCodes.ServicesProcess);

        int? providerId = null;

        if (process)
        {
            providerId = await ProviderEligibility.Eligible(_db)
                .AsNoTracking()
                .Where(x => x.UserId == actorId)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync();
        }

        if (!own && !providerId.HasValue)
            return Forbid();

        var requests = await _db.ServiceRequests
            .AsNoTracking()
            .Include(x => x.ServiceProvider)
            .Include(x => x.Quotation)
            .Include(x => x.Payments)
            .Where(x =>
                (own && x.UserId == actorId) ||
                (providerId.HasValue &&
                 x.ServiceProviderId == providerId.Value))
            .OrderByDescending(x => x.CreatedAt)
            .Take(200)
            .ToListAsync();

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return View(requests);
    }
}