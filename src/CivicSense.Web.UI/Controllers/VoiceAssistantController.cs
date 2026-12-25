using System.Security.Claims;
using CivicSense.DataAccess;
using CivicSense.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    // Only users with the Admin role can access these endpoints.
    [Authorize(Roles = "Admin")]
    public class VoiceAssistantController : Controller
    {
        private readonly ApplicationDbContext _db;

        public VoiceAssistantController(ApplicationDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> Status(
            CancellationToken cancellationToken)
        {
            var admin = await GetAdminAsync(cancellationToken);

            if (admin == null)
                return Forbid();

            Response.Headers["Cache-Control"] = "no-store";

            return Json(new
            {
                enabled = admin.VoiceCommandsEnabled
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetEnabled(
            [FromForm] bool enabled,
            CancellationToken cancellationToken)
        {
            var admin = await GetAdminAsync(cancellationToken);

            if (admin == null)
                return Forbid();

            admin.VoiceCommandsEnabled = enabled;

            await _db.SaveChangesAsync(cancellationToken);

            return Json(new
            {
                success = true,
                enabled = admin.VoiceCommandsEnabled
            });
        }

        private async Task<CivicSense.Entities.User?> GetAdminAsync(
            CancellationToken cancellationToken)
        {
            var idValue = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(idValue, out int adminId))
                return null;

            return await _db.Users.FirstOrDefaultAsync(
                u => u.Id == adminId &&
                     u.Role == UserRoleLookup.Admin &&
                     u.IsActive,
                cancellationToken);
        }
    }
}