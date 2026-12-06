
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation;

public sealed class CommunityFeedService
    : ICommunityFeedService
{
    private const int DefaultPageSize = 12;

    private readonly ApplicationDbContext _db;

    public CommunityFeedService(
        ApplicationDbContext db)
    {
        _db = db;
    }

    // One shared publication predicate for list
    // and details queries.
    private IQueryable<Issue> PublishedIssues()
    {
        return _db.Issues
            .AsNoTracking()
            .Where(IssueAccess.PublishedFilter);
    }

    private static IQueryable<CommunityIssueDto>
        ProjectPublicFields(IQueryable<Issue> source)
    {
        return source.Select(issue =>
            new CommunityIssueDto
            {
                Id = issue.Id,

                Title = issue.Title,

                Description = issue.Description,

                CategoryName = issue.Category.Name,

                Status = issue.Status,

                Priority = issue.Priority,

                CreatedAt = issue.CreatedAt
            });
    }

    public async Task<CommunityFeedDto> GetFeedAsync(
        string? search,
        int? categoryId,
        int page,
        CancellationToken cancellationToken = default)
    {
        string term = (search ?? string.Empty).Trim();

        // Limit user-controlled search input.
        if (term.Length > 80)
        {
            term = term[..80];
        }

        int? selectedCategory =
            categoryId.HasValue && categoryId.Value > 0
                ? categoryId
                : null;

        var query = PublishedIssues();

        if (!string.IsNullOrWhiteSpace(term))
        {
            query = query.Where(issue =>
                issue.Title.Contains(term) ||
                issue.Description.Contains(term) ||
                issue.Category.Name.Contains(term));
        }

        if (selectedCategory.HasValue)
        {
            query = query.Where(issue =>
                issue.CategoryId == selectedCategory.Value);
        }

        int total = await query.CountAsync(
            cancellationToken);

        int totalPages = Math.Max(
            1,
            (int)Math.Ceiling(
                total / (double)DefaultPageSize));

        // Prevent invalid or overflowing pagination.
        int currentPage = Math.Clamp(
            page, 1, totalPages);

        var ordered = query
            .OrderByDescending(issue => issue.CreatedAt)
            .ThenByDescending(issue => issue.Id)
            .Skip((currentPage - 1) * DefaultPageSize)
            .Take(DefaultPageSize);

        var items = await ProjectPublicFields(ordered)
            .ToListAsync(cancellationToken);

        return new CommunityFeedDto
        {
            Items = items,
            Search = term,
            CategoryId = selectedCategory,
            Page = currentPage,
            PageSize = DefaultPageSize,
            TotalCount = total
        };
    }

    public async Task<CommunityIssueDto?> GetDetailsAsync(
        int issueId,
        CancellationToken cancellationToken = default)
    {
        if (issueId <= 0)
        {
            return null;
        }

        // The same publication filter is applied to
        // direct-detail URLs. Guessing an ID cannot
        // reveal a pending, rejected or private report.
        var query = PublishedIssues()
            .Where(issue => issue.Id == issueId);

        return await ProjectPublicFields(query)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
