using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Implementation;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CivicSense.Tests
{
    public class OnlinePaymentIntegrationTests
    {
        [Fact]
        public async Task PaidOnce_IsCompletedAndNotifiedOnce()
        {
            await RunAsync(async t =>
            {
                string id = await t.StartAsync();

                Assert.Equal(1500.50m, t.Gateway.LastOrder!.Amount);
                Assert.Equal(PaymentStatusLookup.Processing,
                    (await t.PaymentAsync(id)).Status);

                // Nothing is believed before SSLCommerz confirms it.
                t.Gateway.Answer(id, "PROCESSING");
                await t.ConfirmAsync(id);
                Assert.Equal(PaymentStatusLookup.Processing,
                    (await t.PaymentAsync(id)).Status);

                // The browser and the notice arrive together.
                t.Gateway.Answer(id, "VALID");
                await Task.WhenAll(Enumerable.Range(0, 6)
                    .Select(_ => t.ConfirmAsync(id)));

                var payment = await t.PaymentAsync(id);
                Assert.Equal(PaymentStatusLookup.Completed,
                    payment.Status);
                Assert.NotNull(payment.PaidAt);
                Assert.Contains("BANK1", payment.ReviewNote);

                await using var db = t.NewContext();
                Assert.Equal(1, await db.Notifications.CountAsync(x =>
                    x.UserId == t.Resident));
                Assert.Equal(1, await db.Notifications.CountAsync(x =>
                    x.UserId == t.ProviderUser));

                // A late "failed" cannot undo it, and it
                // cannot be paid a second time.
                t.Gateway.Answer(id, "FAILED");
                await t.ConfirmAsync(id);
                Assert.Equal(PaymentStatusLookup.Completed,
                    (await t.PaymentAsync(id)).Status);
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.StartAsync());
            });
        }

        [Fact]
        public async Task FailedOrCancelled_CanBePaidAgain()
        {
            await RunAsync(async t =>
            {
                string first = await t.StartAsync();
                t.Gateway.Answer(first, "FAILED");
                await t.ConfirmAsync(first);
                Assert.Equal(PaymentStatusLookup.Failed,
                    (await t.PaymentAsync(first)).Status);

                string second = await t.StartAsync();
                t.Gateway.Answer(second, "CANCELLED");
                await t.ConfirmAsync(second);
                Assert.Equal(PaymentStatusLookup.Cancelled,
                    (await t.PaymentAsync(second)).Status);

                // Paid, but the browser never came back:
                // the next start finds it instead of charging again.
                string third = await t.StartAsync();
                t.Gateway.Answer(third, "VALID");
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.StartAsync());
                Assert.Equal(PaymentStatusLookup.Completed,
                    (await t.PaymentAsync(third)).Status);

                Assert.Null(await t.ConfirmAsync("CSUNKNOWN"));
                Assert.Null(await t.ConfirmAsync(null));
            });
        }

        [Fact]
        public async Task WrongAmountOrRisk_GoesToAdministrator()
        {
            await RunAsync(async t =>
            {
                string id = await t.StartAsync();
                t.Gateway.Answer(id, "VALID", amount: 10m);
                await t.ConfirmAsync(id);

                var payment = await t.PaymentAsync(id);
                Assert.Equal(PaymentStatusLookup.Pending,
                    payment.Status);
                Assert.Null(payment.PaidAt);
                Assert.Contains("different", payment.ReviewNote);

                await using var db = t.NewContext();
                Assert.Equal(1, await db.Notifications.CountAsync(x =>
                    x.UserId == t.Admin));
            });

            await RunAsync(async t =>
            {
                string id = await t.StartAsync();
                t.Gateway.Answer(id, "VALID", risky: true);
                await t.ConfirmAsync(id);
                Assert.Equal(PaymentStatusLookup.Pending,
                    (await t.PaymentAsync(id)).Status);
            });
        }

        [Fact]
        public async Task TwoPaidPages_KeepOnePaymentAndReportTheOther()
        {
            await RunAsync(async t =>
            {
                string older = await t.StartAsync();
                string newer = await t.StartAsync();
                Assert.Equal(PaymentStatusLookup.Cancelled,
                    (await t.PaymentAsync(older)).Status);

                t.Gateway.Answer(older, "VALID");
                t.Gateway.Answer(newer, "VALID");
                await Task.WhenAll(
                    t.ConfirmAsync(older), t.ConfirmAsync(newer));
                await t.ConfirmAsync(older);
                await t.ConfirmAsync(newer);

                var all = new[]
                {
                    await t.PaymentAsync(older),
                    await t.PaymentAsync(newer)
                };
                Assert.Single(all, x =>
                    x.Status == PaymentStatusLookup.Completed);
                var extra = Assert.Single(all, x =>
                    x.Status == PaymentStatusLookup.Cancelled);
                Assert.Contains("refunded", extra.ReviewNote);

                await using var db = t.NewContext();
                Assert.Equal(1, await db.Notifications.CountAsync(x =>
                    x.UserId == t.Admin));
            });
        }

        [Fact]
        public async Task OfflineReference_IsReplacedByProvenPayment()
        {
            await RunAsync(async t =>
            {
                string id = await t.StartAsync();

                await using (var db = t.NewContext())
                {
                    db.Add(new PaymentTransaction
                    {
                        ServiceRequestId = t.Request,
                        Amount = 1500.50m,
                        PaymentMethod = "bKash",
                        GatewayTransactionId = "OFFLINE-1",
                        Status = PaymentStatusLookup.Pending
                    });
                    await db.SaveChangesAsync();
                }

                t.Gateway.Answer(id, "VALID");
                await t.ConfirmAsync(id);

                await using var check = t.NewContext();
                Assert.Equal(PaymentStatusLookup.Completed,
                    (await t.PaymentAsync(id)).Status);
                Assert.Equal(PaymentStatusLookup.Cancelled,
                    (await check.PaymentTransactions.SingleAsync(x =>
                        x.GatewayTransactionId == "OFFLINE-1")).Status);
            });
        }

        [Fact]
        public async Task Start_ChecksOwnerQuotationAndGateway()
        {
            await RunAsync(async t =>
            {
                await Assert.ThrowsAsync<KeyNotFoundException>(
                    () => t.StartAsync(t.ProviderUser));

                t.Gateway.IsDown = true;
                await Assert.ThrowsAsync<SslCommerzException>(
                    () => t.StartAsync());
                t.Gateway.IsDown = false;

                await using var db = t.NewContext();
                Assert.Empty(await db.PaymentTransactions.ToListAsync());

                var quote = await db.Set<ServiceQuotation>()
                    .SingleAsync();
                quote.Amount = 9m;
                await db.SaveChangesAsync();
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.StartAsync());

                quote.Amount = 1500.50m;
                quote.Status = ServiceQuotation.Proposed;
                await db.SaveChangesAsync();
                await Assert.ThrowsAsync<ValidationException>(
                    () => t.StartAsync());
            });
        }

        // ==========================================
        // HELPERS
        // ==========================================
        private sealed class FakeGateway : ISslCommerzClient
        {
            private readonly Dictionary<string, SslCommerzPayment>
                _answers = new();

            public SslCommerzOrder? LastOrder { get; private set; }
            public bool IsDown { get; set; }

            public void Answer(string id, string status,
                decimal amount = 1500.50m, bool risky = false)
            {
                _answers[id] = new SslCommerzPayment
                {
                    Status = status,
                    TransactionId = id,
                    ValidationId = "V" + id,
                    Amount = amount,
                    Currency = "BDT",
                    BankTransactionId = "BANK1",
                    CardType = "VISA-Test",
                    IsRisky = risky
                };
            }

            public Task<string> StartAsync(SslCommerzOrder order)
            {
                if (IsDown)
                    throw new SslCommerzException("Down");

                LastOrder = order;
                return Task.FromResult("https://sandbox.test/pay");
            }

            public Task<SslCommerzPayment?> FindAsync(
                string transactionId, string? validationId)
            {
                return Task.FromResult(
                    _answers.GetValueOrDefault(transactionId));
            }
        }

        private sealed class Setup
        {
            private readonly DbContextOptions<ApplicationDbContext>
                _options;

            public Setup(
                DbContextOptions<ApplicationDbContext> options)
            {
                _options = options;
            }

            public FakeGateway Gateway { get; } = new();
            public int Resident { get; set; }
            public int ProviderUser { get; set; }
            public int Admin { get; set; }
            public int Request { get; set; }

            public ApplicationDbContext NewContext() => new(_options);

            public async Task<string> StartAsync(int? actor = null)
            {
                await using var db = NewContext();
                await new OnlinePaymentService(db, Gateway).StartAsync(
                    Request, actor ?? Resident, "http://test/", null);
                return Gateway.LastOrder!.TransactionId;
            }

            public async Task<OnlinePaymentResultDto?> ConfirmAsync(
                string? id)
            {
                await using var db = NewContext();
                return await new OnlinePaymentService(db, Gateway)
                    .ConfirmAsync(id, null);
            }

            public async Task<PaymentTransaction> PaymentAsync(string id)
            {
                await using var db = NewContext();
                return await db.PaymentTransactions.SingleAsync(x =>
                    x.GatewayTransactionId == id);
            }
        }

        private static async Task RunAsync(Func<Setup, Task> test)
        {
            // Never uses or deletes the development CivicSenseDB database.
            var options =
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlServer(
                        @"Server=(localdb)\MSSQLLocalDB;" +
                        $"Database=CivicSense_Pay_{Guid.NewGuid():N};" +
                        "Trusted_Connection=True;" +
                        "TrustServerCertificate=True;")
                    .Options;

            await using var db = new ApplicationDbContext(options);

            try
            {
                await db.Database.MigrateAsync();

                var people = new[]
                {
                    UserRoleLookup.Resident,
                    UserRoleLookup.Resident,
                    UserRoleLookup.Admin
                }
                .Select((role, i) => new User
                {
                    FullName = $"Person {i}",
                    Email = $"person{i}@pay.test",
                    PasswordHash = "not-used",
                    Role = role,
                    IsActive = true
                })
                .ToList();
                db.AddRange(people);
                await db.SaveChangesAsync();

                var provider = new ServiceProvider
                {
                    UserId = people[1].Id,
                    BusinessName = "Test Plumbing",
                    ServiceType = "Plumbing",
                    ServiceArea = "Test Area",
                    IsVerified = true,
                    IsActive = true
                };
                db.Add(provider);
                await db.SaveChangesAsync();

                var request = new ServiceRequest
                {
                    UserId = people[0].Id,
                    ServiceProviderId = provider.Id,
                    Description = "Fix the tap.",
                    ServiceAddress = "Test Street",
                    Status = ServiceRequestStatusLookup.Accepted
                };
                db.Add(request);
                await db.SaveChangesAsync();

                db.Add(new ServiceQuotation
                {
                    ServiceRequestId = request.Id,
                    Amount = 1500.50m,
                    Status = ServiceQuotation.Accepted
                });
                await db.SaveChangesAsync();

                await test(new Setup(options)
                {
                    Resident = people[0].Id,
                    ProviderUser = people[1].Id,
                    Admin = people[2].Id,
                    Request = request.Id
                });
            }
            finally
            {
                await db.Database.EnsureDeletedAsync();
            }
        }
    }
}
