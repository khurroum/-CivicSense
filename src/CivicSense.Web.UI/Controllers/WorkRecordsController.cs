using System.Security.Claims;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicSense.Web.UI.Controllers
{
    // Which staff member or provider got which work, when, and how
    // it went. Read only.
    [Authorize(Roles = "Admin")]
    public class WorkRecordsController : Controller
    {
        private readonly IWorkRecordService _records;
        private readonly IPermissionService _permissions;

        public WorkRecordsController(
            IWorkRecordService records,
            IPermissionService permissions)
        {
            _records = records;
            _permissions = permissions;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string? who,
            int? person,
            string? period,
            string? search,
            WorkResult? result,
            int? job,
            int page = 1)
        {
            if (!int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out int actorId))
            {
                return Forbid();
            }

            // The same people who can open Private Issue Review.
            bool canSeeProviders =
                await _permissions.HasPermissionAsync(
                    actorId, PermissionCodes.ProvidersAssign) ||
                await _permissions.HasPermissionAsync(
                    actorId, PermissionCodes.ProvidersReview);

            bool providers = who == "providers";

            if (providers && !canSeeProviders)
                return Forbid();

            var people = providers
                ? await _records.GetProvidersAsync()
                : await _records.GetStaffAsync();

            DateTime now = DateTime.UtcNow;
            DateTime? from = period switch
            {
                "week" => now.AddDays(-7),
                "month" => now.AddDays(-30),
                "year" => new DateTime(now.Year, 1, 1),
                _ => null
            };

            if (from == null)
            {
                period = null;
            }
            else
            {
                foreach (var x in people)
                    x.Jobs.RemoveAll(j => j.GivenAt < from);

                people = people
                    .OrderByDescending(x => x.Jobs.Count)
                    .ThenBy(x => x.Name).ToList();
            }

            var chosen = people.FirstOrDefault(x => x.Id == person);
            search = string.IsNullOrWhiteSpace(search)
                ? null : search.Trim();

            var found = (chosen == null
                    ? people.SelectMany(x => x.Jobs) : chosen.Jobs)
                .Where(x => search == null || Matches(x, search))
                .OrderByDescending(x => x.GivenAt)
                .ThenByDescending(x => x.JobId)
                .ToList();

            var jobs = result == null
                ? found
                : found.Where(x => x.Result == result).ToList();

            // A stamp opens the page that contains its job.
            int index = job == null
                ? -1 : jobs.FindIndex(x => x.JobId == job);

            int size = WorkRecordsViewModel.PageSize;
            int pages = Math.Max(1, (jobs.Count + size - 1) / size);
            page = index >= 0
                ? index / size + 1 : Math.Clamp(page, 1, pages);

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(new WorkRecordsViewModel
            {
                Providers = providers,
                CanSeeProviders = canSeeProviders,
                People = people,
                Period = period,
                Person = chosen,
                Search = search,
                Result = result,
                Found = found,
                Page = page,
                Jobs = jobs.Skip((page - 1) * size)
                    .Take(size).ToList()
            });
        }

        private static bool Matches(WorkJobDto job, string text)
        {
            return ("#" + job.IssueId) == text ||
                job.IssueId?.ToString() == text ||
                new[]
                {
                    job.Title, job.Category,
                    job.PersonName, job.CreatorName
                }
                .Any(x => x.Contains(
                    text, StringComparison.OrdinalIgnoreCase));
        }
    }
}
