
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize(Roles = "Resident")]
    public sealed class MyIssuePhotosController : Controller
    {
        private readonly IIssueService _issues;
        private readonly ApplicationDbContext _db;

        public MyIssuePhotosController(
            IIssueService issues,
            ApplicationDbContext db)
        {
            _issues = issues;
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            string? raw = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(raw, out int actorId)
                || actorId <= 0)
                return Unauthorized();

            // The service returns the Resident's own
            // authorized, non-archived issue list.
            var mine = await _issues.GetMyIssuesAsync(actorId);

            var ids = mine.Select(x => x.Id).ToList();

            var images = await _db.IssueImages
                .AsNoTracking()
                .Where(x =>
                    ids.Contains(x.IssueId) &&
                    x.IsCurrent &&
                    !x.IsWithdrawn)
                .OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id,
                    x.IssueId
                })
                .ToListAsync();

            Response.Headers["Cache-Control"] =
                "private, no-store, max-age=0";

            return Json(images
                .GroupBy(x => x.IssueId)
                .Select(x => new
                {
                    issueId = x.Key,
                    photoIds = x
                        .Select(y => y.Id)
                        .Take(5)
                        .ToArray()
                })
                .ToList());
        }
    }
}
