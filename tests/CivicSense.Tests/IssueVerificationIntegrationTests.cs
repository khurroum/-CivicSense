using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.DataAccess.Implementation;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Implementation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CivicSense.Tests
{
    public class IssueVerificationIntegrationTests
    {
        [Fact]
        public async Task Complete_ClosesIssueAndSavesFeedback()
        {
            await RunAsync(async t =>
            {
                Assert.Equal(VerificationState.WaitingForReporter,
                    await t.StateAsync());

                // Only the reporter may answer.
                await Assert.ThrowsAsync<UnauthorizedAccessException>(
                    () => t.VerifyAsync(t.Other, true, 5, null));
                await Assert.ThrowsAsync<UnauthorizedAccessException>(
                    () => t.VerifyAsync(t.Staff, true, 5, null));

                await t.VerifyAsync(t.Owner, true, 4, " Good work ");

                Assert.Equal(VerificationState.Completed,
                    await t.StateAsync());

                await using var db = t.NewContext();
                var feedback = await db.Feedbacks.SingleAsync();
                Assert.Equal(4, feedback.Rating);
                Assert.Equal("Good work", feedback.Comment);
                Assert.True(feedback.IsResolutionConfirmed);
                Assert.Empty(await db.Notifications
                    .Where(x => x.NotificationType ==
                        NotificationTypes.CompletionDisputed)
                    .ToListAsync());

                // The answer is final.
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.VerifyAsync(t.Owner, false, 1, "Changed"));
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.DecideAsync(t.Admin, false, "More"));
            });
        }

        [Fact]
        public async Task NotComplete_MoreWork_ThenVerifiedAgain()
        {
            await RunAsync(async t =>
            {
                // A reason and a valid rating are required.
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.VerifyAsync(t.Owner, false, 1, "  "));
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.VerifyAsync(t.Owner, false, 0, "Bad"));
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.VerifyAsync(t.Owner, null, 3, "Bad"));

                await t.VerifyAsync(t.Owner, false, 1, "Still broken");
                Assert.Equal(VerificationState.WaitingForAdmin,
                    await t.StateAsync());

                await using (var db = t.NewContext())
                {
                    var message = await db.Notifications.SingleAsync(
                        x => x.NotificationType ==
                            NotificationTypes.CompletionDisputed);
                    Assert.Equal(t.Admin, message.UserId);
                    Assert.Contains("Still broken", message.Message);

                    var item = Assert.Single(await t.Workflow(db)
                        .GetAdminQueueAsync(t.Admin));
                    Assert.Equal("Still broken", item.Dispute!.Comment);

                    // It cannot be archived before the decision.
                    await Assert.ThrowsAsync<ValidationException>(
                        () => t.Issues(db)
                            .ArchiveAsync(t.IssueId, t.Owner));
                }

                await Assert.ThrowsAsync<UnauthorizedAccessException>(
                    () => t.DecideAsync(t.Owner, true, null));
                await Assert.ThrowsAsync<UnauthorizedAccessException>(
                    () => t.DecideAsync(t.Staff, true, null));
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.DecideAsync(t.Admin, false, " "));

                await t.DecideAsync(t.Admin, false, "Fix the corner");

                await using (var db = t.NewContext())
                {
                    var issue = await db.Issues.SingleAsync();
                    Assert.Equal(IssueStatusLookup.InProgress,
                        issue.Status);
                    Assert.Null(issue.ResolvedAt);

                    var work = Assert.Single(await t.Workflow(db)
                        .GetMyAssignmentsAsync(t.Staff));
                    Assert.Equal("Fix the corner", work.MoreWorkNote);
                    Assert.Empty(await db.Feedbacks.ToListAsync());
                }

                // Not possible again until staff finish the work.
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.VerifyAsync(t.Owner, true, 5, null));

                await using (var db = t.NewContext())
                    await t.Workflow(db)
                        .ResolveAsync(t.IssueId, t.Staff);

                await t.VerifyAsync(t.Owner, true, 5, null);
                Assert.Equal(VerificationState.Completed,
                    await t.StateAsync());

                await using (var db = t.NewContext())
                {
                    Assert.Equal(new[] { 1, 2 },
                        await db.IssueVerifications
                            .OrderBy(x => x.Round)
                            .Select(x => x.Round)
                            .ToArrayAsync());
                }
            });
        }

        [Fact]
        public async Task NotComplete_AdminCanConfirmComplete()
        {
            await RunAsync(async t =>
            {
                await t.VerifyAsync(t.Owner, false, 2, "Not happy");
                await t.DecideAsync(t.Admin, true, null);

                Assert.Equal(VerificationState.Completed,
                    await t.StateAsync());

                await using var db = t.NewContext();
                Assert.Equal(IssueStatusLookup.Resolved,
                    (await db.Issues.SingleAsync()).Status);
                var feedback = await db.Feedbacks.SingleAsync();
                Assert.False(feedback.IsResolutionConfirmed);
                Assert.Empty(await t.Workflow(db)
                    .GetAdminQueueAsync(t.Admin));

                await Assert.ThrowsAsync<ValidationException>(
                    () => t.DecideAsync(t.Admin, false, "Again"));
            });
        }

        [Fact]
        public async Task MoreWork_WhenStaffLeft_ReturnsToReviewQueue()
        {
            await RunAsync(async t =>
            {
                await t.VerifyAsync(t.Owner, false, 2, "Not done");

                await using (var db = t.NewContext())
                {
                    (await db.Users.SingleAsync(
                        x => x.Id == t.Staff)).IsActive = false;
                    await db.SaveChangesAsync();
                }

                await t.DecideAsync(t.Admin, false, "Repair again");

                await using (var db = t.NewContext())
                {
                    Assert.Equal(IssueStatusLookup.Reopened,
                        (await db.Issues.SingleAsync()).Status);
                    Assert.False((await db.IssueAssignments
                        .SingleAsync()).IsActive);
                    Assert.Single(await t.Workflow(db)
                        .GetAdminQueueAsync(t.Admin));
                }
            });
        }

        [Fact]
        public async Task PrivateWork_IsVerifiedAndSentBackToProvider()
        {
            await RunAsync(async t =>
            {
                int requestId = await t.MakePrivateAsync();
                Assert.Equal(VerificationState.WaitingForReporter,
                    await t.StateAsync());

                await t.VerifyAsync(t.Owner, false, 2, "Not done");
                await t.DecideAsync(t.Admin, false, "Repair again");

                await using (var db = t.NewContext())
                {
                    var request = await db.ServiceRequests.SingleAsync();
                    Assert.Equal(ServiceRequestStatusLookup.InProgress,
                        request.Status);
                    Assert.Equal(VerificationState.None,
                        await t.StateAsync());

                    request.Status =
                        ServiceRequestStatusLookup.Completed;
                    (await db.ServiceProviders.SingleAsync())
                        .IsActive = false;
                    await db.SaveChangesAsync();
                }

                // The provider left: somebody else can be assigned.
                await t.VerifyAsync(t.Owner, false, 1, "Still broken");
                await t.DecideAsync(t.Admin, false, "New provider");

                await using (var db = t.NewContext())
                {
                    var need = await db.Set<PrivateServiceNeed>()
                        .SingleAsync();
                    Assert.Equal(PrivateServiceNeed.Pending,
                        need.Status);
                    Assert.Null(need.ServiceRequestId);

                    need.Status = PrivateServiceNeed.Assigned;
                    need.ServiceRequestId = requestId;
                    await db.SaveChangesAsync();
                }

                await t.VerifyAsync(t.Owner, true, 5, null);
                Assert.Equal(VerificationState.Completed,
                    await t.StateAsync());

                await using (var db = t.NewContext())
                    Assert.Equal(5,
                        (await db.Feedbacks.SingleAsync()).Rating);
            });
        }

        [Fact]
        public async Task Photo_IsOptionalAndOnlyForPeopleInvolved()
        {
            await RunAsync(async t =>
            {
                await t.VerifyAsync(
                    t.Owner, false, 2, "Not done", "photo.jpg");

                await using var db = t.NewContext();
                var service = new IssueVerificationService(
                    db, new UserRepository(db));
                int id = (await db.IssueVerifications
                    .SingleAsync()).Id;

                foreach (int actor in
                    new[] { t.Owner, t.Admin, t.Staff })
                {
                    Assert.Equal("photo.jpg",
                        await service.GetPhotoAsync(id, actor));
                }

                Assert.Null(await service.GetPhotoAsync(id, t.Other));

                var item = Assert.Single(await t.Workflow(db)
                    .GetAdminQueueAsync(t.Admin));
                Assert.Equal(id, item.Dispute!.PhotoId);
            });
        }

        [Fact]
        public async Task WorkRecords_FollowTheStaffJob()
        {
            await RunAsync(async t =>
            {
                Assert.Equal(WorkResult.WaitingForCheck,
                    (await t.StaffJobAsync()).Result);

                await t.VerifyAsync(t.Owner, false, 2, "Not done");
                var job = await t.StaffJobAsync();
                Assert.Equal(WorkResult.NotComplete, job.Result);
                Assert.Equal(2, job.Rating);
                Assert.Equal("Owner", job.CreatorName);
                Assert.Equal("Admin", job.GivenBy);
                Assert.NotNull(job.FinishedAt);

                await t.DecideAsync(t.Admin, false, "Repair again");
                job = await t.StaffJobAsync();
                Assert.Equal(WorkResult.NotComplete, job.Result);
                Assert.Equal(1, job.TimesSentBack);
                Assert.Null(job.FinishedAt);

                await using (var db = t.NewContext())
                    await t.Workflow(db)
                        .ResolveAsync(t.IssueId, t.Staff);
                await t.VerifyAsync(t.Owner, true, 5, null);

                job = await t.StaffJobAsync();
                Assert.Equal(WorkResult.Complete, job.Result);
                Assert.Equal(5, job.Rating);

                // Taken back: the job stays in the record.
                await using (var db = t.NewContext())
                {
                    var assignment =
                        await db.IssueAssignments.SingleAsync();
                    assignment.IsActive = false;
                    assignment.UnassignedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }

                job = await t.StaffJobAsync();
                Assert.Equal(WorkResult.Ended, job.Result);
                Assert.Equal(5, job.Rating);
            });
        }

        [Fact]
        public async Task WorkRecords_FollowTheProviderJob()
        {
            await RunAsync(async t =>
            {
                int requestId = await t.MakePrivateAsync();

                async Task<WorkJobDto> JobAsync()
                {
                    await using var db = t.NewContext();
                    return Assert.Single(Assert.Single(
                        await new WorkRecordService(db)
                            .GetProvidersAsync()).Jobs);
                }

                Assert.Equal(WorkResult.WaitingForCheck,
                    (await JobAsync()).Result);

                await t.VerifyAsync(t.Owner, true, 4, "Good");
                var job = await JobAsync();
                Assert.Equal(requestId, job.JobId);
                Assert.Equal(WorkResult.Complete, job.Result);
                Assert.Equal(4, job.Rating);
                Assert.Equal("Owner", job.CreatorName);

                // Somebody else has the issue now.
                await using (var db = t.NewContext())
                {
                    var need = await db.Set<PrivateServiceNeed>()
                        .SingleAsync();
                    need.Status = PrivateServiceNeed.Pending;
                    need.ServiceRequestId = null;
                    await db.SaveChangesAsync();
                }

                Assert.Equal(WorkResult.Ended,
                    (await JobAsync()).Result);
            });
        }

        private static async Task RunAsync(Func<TestData, Task> test)
        {
            // Never uses or deletes the development CivicSenseDB database.
            var connectionString =
                @"Server=(localdb)\MSSQLLocalDB;" +
                $"Database=CivicSense_Verify_{Guid.NewGuid():N};" +
                "Trusted_Connection=True;TrustServerCertificate=True;";

            var data = new TestData(
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlServer(connectionString).Options);

            await using var db = data.NewContext();
            try
            {
                await db.Database.MigrateAsync();
                await data.CreateResolvedIssueAsync();
                await test(data);
            }
            finally
            {
                await db.Database.EnsureDeletedAsync();
            }
        }

        private sealed class TestData
        {
            private readonly DbContextOptions<ApplicationDbContext>
                _options;

            public TestData(
                DbContextOptions<ApplicationDbContext> options)
            {
                _options = options;
            }

            public int Owner, Other, Staff, Admin, IssueId;

            // A new context for every step, like a web request.
            public ApplicationDbContext NewContext() => new(_options);

            public IssueWorkflowService Workflow(
                ApplicationDbContext db) =>
                new(db, new IssueRepository(db),
                    new UserRepository(db),
                    new IssueAssignmentRepository(db),
                    new IssueStatusHistoryRepository(db),
                    new NotificationRepository(db),
                    new IssueWorkflowQueryRepository(db));

            public IssueService Issues(ApplicationDbContext db) =>
                new(new IssueRepository(db), new UserRepository(db),
                    new CategoryRepository(db),
                    new IssueAssignmentRepository(db),
                    new IssueStatusHistoryRepository(db), db);

            public async Task VerifyAsync(
                int actor, bool? complete, int rating, string? comment,
                string? photo = null)
            {
                await using var db = NewContext();
                await new IssueVerificationService(
                    db, new UserRepository(db)).VerifyAsync(
                        IssueId, actor, new VerifyCompletionDto
                        {
                            IsComplete = complete,
                            Rating = rating,
                            Comment = comment
                        }, photo);
            }

            public async Task DecideAsync(
                int actor, bool complete, string? note)
            {
                await using var db = NewContext();
                await new IssueVerificationService(
                    db, new UserRepository(db)).DecideAsync(
                        IssueId, actor, complete, note);
            }

            public async Task<VerificationState> StateAsync()
            {
                await using var db = NewContext();
                return (await new IssueVerificationService(
                    db, new UserRepository(db))
                    .GetAsync(IssueId, Owner)).State;
            }

            public async Task<WorkJobDto> StaffJobAsync()
            {
                await using var db = NewContext();
                return Assert.Single(Assert.Single(
                    await new WorkRecordService(db)
                        .GetStaffAsync()).Jobs);
            }

            public async Task CreateResolvedIssueAsync()
            {
                await using var db = NewContext();

                var people = new[]
                {
                    NewUser("Owner", UserRoleLookup.Resident),
                    NewUser("Other", UserRoleLookup.Resident),
                    NewUser("Staff", UserRoleLookup.Staff),
                    NewUser("Admin", UserRoleLookup.Admin)
                };
                var category = new Category
                {
                    Name = "Test Roads",
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };
                db.Users.AddRange(people);
                db.Categories.Add(category);
                await db.SaveChangesAsync();

                Owner = people[0].Id;
                Other = people[1].Id;
                Staff = people[2].Id;
                Admin = people[3].Id;

                var issue = new Issue
                {
                    ReporterId = Owner,
                    CategoryId = category.Id,
                    Title = "Broken road",
                    Description = "A test issue for verification.",
                    Address = "Test Street",
                    ModerationStatus =
                        IssueModerationStatusLookup.Approved
                };
                db.Issues.Add(issue);
                await db.SaveChangesAsync();
                IssueId = issue.Id;

                var workflow = Workflow(db);
                await workflow.ReviewAsync(IssueId, Admin);
                await workflow.AssignAsync(IssueId, Staff, Admin);
                await workflow.StartWorkAsync(IssueId, Staff);
                await workflow.ResolveAsync(IssueId, Staff);
            }

            // Turns the issue into private work that a
            // provider has completed.
            public async Task<int> MakePrivateAsync()
            {
                await using var db = NewContext();

                var group = await db.PermissionGroups
                    .FirstOrDefaultAsync(
                        x => x.Name == "Service Provider");
                if (group == null)
                {
                    group = new PermissionGroup
                    {
                        Name = "Service Provider",
                        IsActive = true
                    };
                    db.PermissionGroups.Add(group);
                    await db.SaveChangesAsync();
                }

                (await db.Users.SingleAsync(x => x.Id == Other))
                    .CustomRoleId = group.Id;

                var issue = await db.Issues.SingleAsync();
                issue.IssueType = IssueTypeLookup.PersonalPrivate;
                issue.Status = IssueStatusLookup.Reported;
                issue.ResolvedAt = null;

                var provider = new ServiceProvider
                {
                    UserId = Other,
                    BusinessName = "Test Plumbing",
                    ServiceType = "Plumbing",
                    ContactNumber = "000",
                    ServiceArea = "Test",
                    IsVerified = true,
                    CreatedAt = DateTime.UtcNow
                };
                db.ServiceProviders.Add(provider);
                await db.SaveChangesAsync();

                var request = new ServiceRequest
                {
                    UserId = Owner,
                    ServiceProviderId = provider.Id,
                    IssueId = IssueId,
                    Description = "Private work",
                    ServiceAddress = "Test Street",
                    Status = ServiceRequestStatusLookup.Completed,
                    CreatedAt = DateTime.UtcNow
                };
                db.ServiceRequests.Add(request);
                await db.SaveChangesAsync();

                db.Add(new PrivateServiceNeed
                {
                    IssueId = IssueId,
                    RequestedServiceType = "Plumbing",
                    Status = PrivateServiceNeed.Assigned,
                    AssignedProviderId = provider.Id,
                    ServiceRequestId = request.Id
                });
                await db.SaveChangesAsync();
                return request.Id;
            }

            private static User NewUser(string name, byte role) =>
                new()
                {
                    FullName = name,
                    Email = $"{name}@verify.test",
                    PasswordHash = "not-used",
                    Role = role,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };
        }
    }
}
