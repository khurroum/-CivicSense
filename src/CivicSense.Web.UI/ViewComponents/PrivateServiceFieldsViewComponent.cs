
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.ViewComponents
{
    public sealed class PrivateServiceFieldsViewModel
    {
        public IssueCreateDto Issue { get; set; } = null!;

        public IReadOnlyList<string> Categories
        { get; set; } = Array.Empty<string>();
    }

    public sealed class PrivateServiceFieldsViewComponent
        : ViewComponent
    {
        private readonly ApplicationDbContext _db;

        public PrivateServiceFieldsViewComponent(
            ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<IViewComponentResult> InvokeAsync(
            IssueCreateDto issue)
        {
            // Include existing registered service types,
            // even if an Admin has not yet found an
            // assignable provider in that category.
            //
            // This lists CATEGORY NAMES ONLY.
            // No provider/user details are exposed.

            var registeredTypes = await _db.ServiceProviders
                .AsNoTracking()
                .Where(p => p.IsActive)
                .Select(p => p.ServiceType)
                .Distinct()
                .ToListAsync();

            var categories =
                PrivateServiceTypeCatalog.StandardTypes
                    .Concat(registeredTypes)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Where(x => !string.Equals(
                        x,
                        PrivateServiceTypeCatalog.Other,
                        StringComparison.OrdinalIgnoreCase))
                    .Distinct(
                        StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x)
                    .ToList();

            var model = new PrivateServiceFieldsViewModel
            {
                Issue = issue,
                Categories = categories
            };

            return View("Default", model);
        }
    }
}
