using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Implementation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CivicSense.Tests
{
    public class WorkQueueIntegrationTests
    {
        private static readonly DateTime Start =
            new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Arrange_StartedWorkFirst_ThenOldest()
        {
            var places = WorkQueueService.Arrange(new[]
            {
                (1, 10, false, Start.AddHours(2)),
                (1, 11, false, Start.AddHours(1)),
                (1, 12, true, Start.AddHours(3)),
                (2, 20, false, Start)
            });

            Assert.Equal(new[] { 12, 11, 10 }, places
                .Where(x => x.WorkerId == 1)
                .OrderBy(x => x.Serial)
                .Select(x => x.JobId));
            Assert.Equal(3, places.First(x => x.JobId == 10).Total);

            // Another worker has a separate queue.
            Assert.Equal(1, places.Single(x => x.JobId == 20).Serial);
        }

        [Fact]
        public async Task PrivateSerials_MoveWhenWorkChanges()
        {
            await RunAsync(async (options, ids) =>
            {
                Assert.Equal(new[] { 1, 2, 3 },
                    await SerialsAsync(options, ids));

                // The provider works on the last job first.
                await SetAsync(options, ids[2],
                    ServiceRequestStatusLookup.InProgress);
                Assert.Equal(new[] { 2, 3, 1 },
                    await SerialsAsync(options, ids));

                // Finished: the others move up.
                await SetAsync(options, ids[2],
                    ServiceRequestStatusLookup.Completed);
                Assert.Equal(new[] { 1, 2, 0 },
                    await SerialsAsync(options, ids));

                await SetAsync(options, ids[0],
                    ServiceRequestStatusLookup.Cancelled);
                Assert.Equal(new[] { 0, 1, 0 },
                    await SerialsAsync(options, ids));
            });
        }

        [Fact]
        public async Task IssuePlaces_ContainOnlyOwnIssues()
        {
            await RunAsync(async (options, ids) =>
            {
                await using var db = new ApplicationDbContext(options);
                var issues = await db.Issues
                    .OrderBy(x => x.Id).ToListAsync();

                var mine = await new WorkQueueService(db)
                    .GetIssuePlacesAsync(issues[1].ReporterId);

                var place = Assert.Single(mine);
                Assert.Equal(issues[1].Id, place.Key);
                Assert.Equal(2, place.Value.Serial);
                Assert.Equal(1, place.Value.Ahead);
                Assert.Equal(3, place.Value.Total);
            });
        }

        [Fact]
        public async Task MovedJob_JoinsAtTheEnd()
        {
            await RunAsync(async (options, ids) =>
            {
                await using (var db = new ApplicationDbContext(options))
                {
                    var request = await db.ServiceRequests
                        .SingleAsync(x => x.Id == ids[0]);

                    db.Add(new PrivateServiceNeed
                    {
                        IssueId = request.IssueId!.Value,
                        RequestedServiceType = "Plumbing",
                        Status = PrivateServiceNeed.Assigned,
                        AssignedProviderId = request.ServiceProviderId,
                        ServiceRequestId = request.Id,
                        ReviewedAt = Start.AddDays(1)
                    });
                    await db.SaveChangesAsync();
                }

                Assert.Equal(new[] { 3, 1, 2 },
                    await SerialsAsync(options, ids));
            });
        }

        // Serial of each request, 0 when it is not in the queue.
        private static async Task<int[]> SerialsAsync(
            DbContextOptions<ApplicationDbContext> options, int[] ids)
        {
            await using var db = new ApplicationDbContext(options);
            int provider = await db.ServiceProviders
                .Select(x => x.Id).SingleAsync();
            var places = (await new WorkQueueService(db)
                    .GetProviderQueuesAsync(provider))
                .ToDictionary(x => x.JobId, x => x.Serial);

            return ids.Select(x => places.GetValueOrDefault(x))
                .ToArray();
        }

        private static async Task SetAsync(
            DbContextOptions<ApplicationDbContext> options,
            int id, byte status)
        {
            await using var db = new ApplicationDbContext(options);
            (await db.ServiceRequests.SingleAsync(x => x.Id == id))
                .Status = status;
            await db.SaveChangesAsync();
        }

        // Three residents, one provider, three open requests.
        private static async Task RunAsync(
            Func<DbContextOptions<ApplicationDbContext>,
                int[], Task> test)
        {
            // Never uses or deletes the development CivicSenseDB database.
            var options =
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlServer(
                        @"Server=(localdb)\MSSQLLocalDB;" +
                        $"Database=CivicSense_Queue_{Guid.NewGuid():N};" +
                        "Trusted_Connection=True;" +
                        "TrustServerCertificate=True;")
                    .Options;

            await using var db = new ApplicationDbContext(options);

            try
            {
                await db.Database.MigrateAsync();

                var people = Enumerable.Range(0, 4)
                    .Select(i => new User
                    {
                        FullName = $"Person {i}",
                        Email = $"person{i}@queue.test",
                        PasswordHash = "not-used",
                        Role = UserRoleLookup.Resident,
                        IsActive = true,
                        CreatedAt = Start
                    })
                    .ToList();
                var category = new Category
                {
                    Name = "Test Homes",
                    IsActive = true,
                    CreatedAt = Start
                };
                db.AddRange(people);
                db.Add(category);
                await db.SaveChangesAsync();

                var provider = new ServiceProvider
                {
                    UserId = people[3].Id,
                    BusinessName = "Test Plumbing",
                    ServiceType = "Plumbing",
                    ServiceArea = "Test Area",
                    IsVerified = true,
                    IsActive = true,
                    CreatedAt = Start
                };
                db.Add(provider);
                await db.SaveChangesAsync();

                var requests = new List<ServiceRequest>();

                for (int i = 0; i < 3; i++)
                {
                    var issue = new Issue
                    {
                        ReporterId = people[i].Id,
                        CategoryId = category.Id,
                        Title = $"Leak {i}",
                        Description = "A test private issue.",
                        Address = "Test Street",
                        IssueType = IssueTypeLookup.PersonalPrivate
                    };
                    db.Add(issue);
                    await db.SaveChangesAsync();

                    requests.Add(new ServiceRequest
                    {
                        UserId = people[i].Id,
                        ServiceProviderId = provider.Id,
                        IssueId = issue.Id,
                        Description = issue.Description,
                        ServiceAddress = issue.Address,
                        Status = ServiceRequestStatusLookup.Pending,
                        CreatedAt = Start.AddHours(i)
                    });
                    db.Add(requests[i]);
                    await db.SaveChangesAsync();
                }

                await test(options,
                    requests.Select(x => x.Id).ToArray());
            }
            finally
            {
                await db.Database.EnsureDeletedAsync();
            }
        }
    }
}
