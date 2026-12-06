
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Implementation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CivicSense.Tests;

public sealed class CommunityFeedIntegrationTests
{
    private static ApplicationDbContext CreateContext(
        string connectionString)
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(connectionString)
                .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task CommunityFeed_ShouldExposeOnlyPublishedIssues()
    {
        string databaseName =
            $"CivicSense_Community_{Guid.NewGuid():N}";

        string connectionString =
            @"Server=(localdb)\MSSQLLocalDB;" +
            $"Database={databaseName};" +
            "Trusted_Connection=True;" +
            "TrustServerCertificate=True;";

        try
        {
            await using var db =
                CreateContext(connectionString);

            await db.Database.MigrateAsync();

            var resident = new User
            {
                FullName = "Community Test Resident",
                Email = "community-test@example.test",
                PasswordHash = "TEST_ONLY_PLACEHOLDER",
                Role = UserRoleLookup.Resident,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            var category = new Category
            {
                Name = "Test Community Roads",
                Description = "Community integration test",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            db.Users.Add(resident);
            db.Categories.Add(category);

            await db.SaveChangesAsync();

            Issue MakeIssue(
                string title,
                byte moderationStatus,
                byte workflowStatus,
                bool archived = false,
                byte issueType = IssueTypeLookup.PublicCivic)
            {
                return new Issue
                {
                    ReporterId = resident.Id,
                    CategoryId = category.Id,

                    Title = title,
                    Description =
                        $"Description for {title}.",

                    Address = "Private Test Address",

                    IssueType = issueType,
                    ModerationStatus = moderationStatus,
                    Status = workflowStatus,

                    Priority = IssuePriorityLookup.Medium,
                    IsArchived = archived,
                    CreatedAt = DateTime.UtcNow
                };
            }

            // SHOULD BE PUBLISHED

            var assigned = MakeIssue(
                "Pothole on Main Road",
                IssueModerationStatusLookup.Approved,
                IssueStatusLookup.Assigned);

            var working = MakeIssue(
                "Damaged Streetlight",
                IssueModerationStatusLookup.Approved,
                IssueStatusLookup.InProgress);

            var resolved = MakeIssue(
                "Blocked Drainage",
                IssueModerationStatusLookup.Approved,
                IssueStatusLookup.Resolved);

            // SHOULD NOT BE PUBLISHED

            var pending = MakeIssue(
                "Awaiting Moderation",
                IssueModerationStatusLookup.Pending,
                IssueStatusLookup.Reported);

            var rejected = MakeIssue(
                "Rejected Submission",
                IssueModerationStatusLookup.Rejected,
                IssueStatusLookup.Reported);

            var privateIssue = MakeIssue(
                "Personal Private Service",
                IssueModerationStatusLookup.Pending,
                IssueStatusLookup.Reported,
                issueType: IssueTypeLookup.PersonalPrivate);

            var archived = MakeIssue(
                "Archived Public Report",
                IssueModerationStatusLookup.Approved,
                IssueStatusLookup.Assigned,
                archived: true);

            var underReview = MakeIssue(
                "Approved But Not Yet Assigned",
                IssueModerationStatusLookup.Approved,
                IssueStatusLookup.UnderReview);

            db.Issues.AddRange(
                assigned,
                working,
                resolved,
                pending,
                rejected,
                privateIssue,
                archived,
                underReview);

            await db.SaveChangesAsync();

            var service = new CommunityFeedService(db);

            // 1. Published results only.
            var feed = await service.GetFeedAsync(
                search: null,
                categoryId: null,
                page: 1);

            Assert.Equal(3, feed.TotalCount);

            Assert.Contains(
                feed.Items,
                item => item.Id == assigned.Id);

            Assert.Contains(
                feed.Items,
                item => item.Id == working.Id);

            Assert.Contains(
                feed.Items,
                item => item.Id == resolved.Id);

            // 2. Hidden reports cannot be accessed
            // through a guessed detail URL.

            Assert.Null(
                await service.GetDetailsAsync(pending.Id));

            Assert.Null(
                await service.GetDetailsAsync(rejected.Id));

            Assert.Null(
                await service.GetDetailsAsync(privateIssue.Id));

            Assert.Null(
                await service.GetDetailsAsync(archived.Id));

            Assert.Null(
                await service.GetDetailsAsync(underReview.Id));

            // 3. Published details are accessible.
            var details =
                await service.GetDetailsAsync(assigned.Id);

            Assert.NotNull(details);
            Assert.Equal(assigned.Title, details.Title);

            // 4. Search operates on published reports.
            var searchResults = await service.GetFeedAsync(
                search: "Pothole",
                categoryId: null,
                page: 1);

            Assert.Single(searchResults.Items);

            Assert.Equal(
                assigned.Id,
                searchResults.Items[0].Id);

            // 5. A forged category selection cannot
            // bypass publication filtering.
            var filtered = await service.GetFeedAsync(
                search: null,
                categoryId: category.Id,
                page: 1);

            Assert.Equal(3, filtered.TotalCount);

            // 6. Public DTOs never include private
            // account/address fields.
            var exposedProperties =
                typeof(CivicSense.Facade.DTOs.CommunityIssueDto)
                    .GetProperties()
                    .Select(x => x.Name)
                    .ToHashSet();

            Assert.DoesNotContain(
                "ReporterId", exposedProperties);

            Assert.DoesNotContain(
                "Address", exposedProperties);

            Assert.DoesNotContain(
                "Latitude", exposedProperties);

            Assert.DoesNotContain(
                "Longitude", exposedProperties);

            Assert.DoesNotContain(
                "ModerationReason", exposedProperties);
        }
        finally
        {
            await using var cleanup =
                CreateContext(connectionString);

            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
