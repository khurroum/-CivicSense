
using CivicSense.DataAccess;
using CivicSense.DataAccess.Implementation;
using CivicSense.Entities;
using CivicSense.Facade.Implementation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CivicSense.Tests;

public sealed class CommunityEngagementIntegrationTests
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
    public async Task CommunityEngagement_ShouldProtectPublishedContent()
    {
        string databaseName =
            $"CivicSense_Engagement_{Guid.NewGuid():N}";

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
                Email = "engagement@example.test",
                PasswordHash = "TEST_ONLY_PLACEHOLDER",
                Role = UserRoleLookup.Resident,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            var category = new Category
            {
                Name = "Community Test Roads",
                Description = "Integration test category",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            db.Users.Add(resident);
            db.Categories.Add(category);

            await db.SaveChangesAsync();

            var published = new Issue
            {
                ReporterId = resident.Id,
                CategoryId = category.Id,

                Title = "Damaged community road",
                Description = "A section of the road is damaged.",
                Address = "Private Test Address",

                IssueType = IssueTypeLookup.PublicCivic,
                ModerationStatus =
                    IssueModerationStatusLookup.Approved,
                Status = IssueStatusLookup.Assigned,
                Priority = IssuePriorityLookup.Medium,

                CreatedAt = DateTime.UtcNow
            };

            var pending = new Issue
            {
                ReporterId = resident.Id,
                CategoryId = category.Id,

                Title = "Unapproved road report",
                Description = "This issue is not yet published.",
                Address = "Private Pending Address",

                IssueType = IssueTypeLookup.PublicCivic,
                ModerationStatus =
                    IssueModerationStatusLookup.Pending,
                Status = IssueStatusLookup.Reported,
                Priority = IssuePriorityLookup.Medium,

                CreatedAt = DateTime.UtcNow
            };

            db.Issues.AddRange(published, pending);

            await db.SaveChangesAsync();

            var issues = new IssueRepository(db);
            var users = new UserRepository(db);
            var assignments =
                new IssueAssignmentRepository(db);

            var confirmationService =
                new IssueConfirmationService(
                    new IssueConfirmationRepository(db),
                    issues,
                    users,
                    assignments);

            var commentService =
                new IssueCommentService(
                    new IssueCommentRepository(db),
                    issues,
                    users,
                    assignments);

            var engagement =
                new CommunityEngagementService(
                    db,
                    confirmationService,
                    commentService);

            // Pending reports remain inaccessible.
            Assert.Null(
                await engagement.GetAsync(
                    pending.Id,
                    resident.Id));

            // One resident can confirm the same
            // issue only once.
            await engagement.SetConfirmationAsync(
                published.Id,
                resident.Id,
                true);

            await engagement.SetConfirmationAsync(
                published.Id,
                resident.Id,
                true);

            // Save a normal public comment.
            await engagement.AddPublicCommentAsync(
                published.Id,
                resident.Id,
                "I have observed this road damage.");

            // Seed an internal note to verify it
            // never appears in community results.
            db.IssueComments.Add(new IssueComment
            {
                IssueId = published.Id,
                UserId = resident.Id,
                Content = "Confidential internal note.",
                IsInternal = true,
                CreatedAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync();

            var result = await engagement.GetAsync(
                published.Id,
                resident.Id);

            Assert.NotNull(result);

            Assert.Equal(1, result.ConfirmationCount);
            Assert.True(result.CurrentUserConfirmed);

            Assert.Equal(1, result.PublicCommentCount);
            Assert.Single(result.Comments);

            Assert.Equal(
                "I have observed this road damage.",
                result.Comments[0].Content);

            Assert.DoesNotContain(
                result.Comments,
                x => x.Content ==
                    "Confidential internal note.");

            // Withdrawal updates existing record.
            await engagement.SetConfirmationAsync(
                published.Id,
                resident.Id,
                false);

            var updated = await engagement.GetAsync(
                published.Id,
                resident.Id);

            Assert.NotNull(updated);

            Assert.Equal(0, updated.ConfirmationCount);
            Assert.False(updated.CurrentUserConfirmed);

            // Posting to an unpublished report
            // must be rejected.
            await Assert.ThrowsAsync<KeyNotFoundException>(
                () => engagement.AddPublicCommentAsync(
                    pending.Id,
                    resident.Id,
                    "This should not be published."));
        }
        finally
        {
            await using var cleanup =
                CreateContext(connectionString);

            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
