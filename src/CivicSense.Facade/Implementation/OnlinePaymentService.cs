using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    // A payment is saved as completed only after SSLCommerz confirms
    // it to this server. What the browser brings back is never trusted.
    public class OnlinePaymentService : IOnlinePaymentService
    {
        public const string Method = "SSLCommerz";

        // Limits set by SSLCommerz for one payment in BDT.
        public const decimal MinAmount = 10m;
        public const decimal MaxAmount = 500000m;

        private readonly ApplicationDbContext _db;
        private readonly ISslCommerzClient _gateway;

        public OnlinePaymentService(
            ApplicationDbContext db, ISslCommerzClient gateway)
        {
            _db = db;
            _gateway = gateway;
        }

        // The same rule is used for offline references.
        public static bool IsPayable(ServiceRequest request)
        {
            return request.Quotation != null &&
                request.Quotation.Status ==
                    ServiceQuotation.Accepted &&
                request.Quotation.Amount > 0 &&
                request.Status is
                    ServiceRequestStatusLookup.Accepted or
                    ServiceRequestStatusLookup.InProgress or
                    ServiceRequestStatusLookup.Completed;
        }

        // ==========================================
        // START
        // ==========================================
        public async Task<string> StartAsync(
            int serviceRequestId,
            int actorId,
            string returnUrl,
            string? notifyUrl)
        {
            var request = await _db.ServiceRequests
                .AsNoTracking()
                .Include(x => x.Quotation)
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.Id == serviceRequestId);

            if (request == null || request.UserId != actorId)
                throw new KeyNotFoundException(
                    "Service request not found.");

            if (!IsPayable(request))
                throw new ValidationException(
                    "You can pay after accepting the quotation.");

            decimal amount = request.Quotation!.Amount;

            if (amount is < MinAmount or > MaxAmount)
                throw new ValidationException(
                    "SSLCommerz accepts payments from 10 to " +
                    "500,000 BDT. Submit a payment reference instead.");

            // An earlier attempt may have been paid just now.
            await CheckRequestAsync(serviceRequestId);

            if (await _db.PaymentTransactions.AnyAsync(x =>
                    x.ServiceRequestId == serviceRequestId &&
                    (x.Status == PaymentStatusLookup.Pending ||
                     x.Status == PaymentStatusLookup.Completed)))
                throw new ValidationException(
                    "This request is already paid, or a payment " +
                    "is waiting for an administrator.");

            var payment = new PaymentTransaction
            {
                ServiceRequestId = serviceRequestId,
                Amount = amount,
                Currency = "BDT",
                PaymentMethod = Method,
                GatewayTransactionId = "CS" + Convert.ToHexString(
                    RandomNumberGenerator.GetBytes(12)),
                Status = PaymentStatusLookup.Processing,
                SubmittedByUserId = actorId,
                CreatedAt = DateTime.UtcNow
            };

            string page = await _gateway.StartAsync(new SslCommerzOrder
            {
                TransactionId = payment.GatewayTransactionId,
                Amount = amount,
                ProductName =
                    $"CivicSense service request {serviceRequestId}",
                CustomerName = request.User.FullName,
                CustomerEmail = request.User.Email,
                CustomerPhone = request.User.PhoneNumber,
                ReturnUrl = returnUrl,
                NotifyUrl = notifyUrl
            });

            // Only the newest attempt stays open. If an older page is
            // paid anyway, ConfirmAsync still records the money.
            var older = await _db.PaymentTransactions
                .Where(x =>
                    x.ServiceRequestId == serviceRequestId &&
                    x.PaymentMethod == Method &&
                    x.Status == PaymentStatusLookup.Processing)
                .ToListAsync();

            foreach (var item in older)
                item.Status = PaymentStatusLookup.Cancelled;

            _db.PaymentTransactions.Add(payment);
            await _db.SaveChangesAsync();

            return page;
        }

        // ==========================================
        // CONFIRM
        // ==========================================
        public async Task<OnlinePaymentResultDto?> CheckRequestAsync(
            int serviceRequestId)
        {
            var open = await _db.PaymentTransactions
                .AsNoTracking()
                .Where(x =>
                    x.ServiceRequestId == serviceRequestId &&
                    x.PaymentMethod == Method &&
                    x.Status == PaymentStatusLookup.Processing)
                .OrderByDescending(x => x.Id)
                .Select(x => x.GatewayTransactionId)
                .FirstOrDefaultAsync();

            return await ConfirmAsync(open, null);
        }

        public async Task<OnlinePaymentResultDto?> ConfirmAsync(
            string? transactionId, string? validationId)
        {
            if (string.IsNullOrWhiteSpace(transactionId))
                return null;

            var payment = await LoadAsync(transactionId);

            if (payment == null)
                return null;

            if (IsSettled(payment))
                return Map(payment);

            var answer = await _gateway.FindAsync(
                transactionId, validationId);

            // The browser and SSLCommerz can report the same payment
            // at the same moment. The loser reloads and tries again.
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    await SaveAnswerAsync(payment, answer);
                    return Map(payment);
                }
                catch (Exception ex) when (
                    attempt < 4 && IsConflict(ex))
                {
                    _db.ChangeTracker.Clear();
                    payment = (await LoadAsync(transactionId))!;

                    if (IsSettled(payment))
                        return Map(payment);
                }
            }
        }

        private async Task SaveAnswerAsync(
            PaymentTransaction payment, SslCommerzPayment? answer)
        {
            if (answer?.IsPaid != true)
            {
                if (payment.Status != PaymentStatusLookup.Processing)
                    return;

                payment.Status = answer?.Status switch
                {
                    "FAILED" => PaymentStatusLookup.Failed,
                    "CANCELLED" or "EXPIRED" or "UNATTEMPTED" =>
                        PaymentStatusLookup.Cancelled,
                    _ => payment.Status
                };

                await _db.SaveChangesAsync();
                return;
            }

            // The row version and the "one active payment per request"
            // index stop duplicates, so no stricter lock is needed.
            await using var transaction =
                await _db.Database.BeginTransactionAsync();

            var request = payment.ServiceRequest;
            string receipt = Receipt(answer);

            var other = await _db.PaymentTransactions
                .FirstOrDefaultAsync(x =>
                    x.ServiceRequestId == payment.ServiceRequestId &&
                    x.Id != payment.Id &&
                    (x.Status == PaymentStatusLookup.Pending ||
                     x.Status == PaymentStatusLookup.Completed));

            bool matches =
                answer.TransactionId == payment.GatewayTransactionId &&
                answer.Amount == payment.Amount &&
                answer.Currency == payment.Currency;

            if (other != null &&
                (other.Status == PaymentStatusLookup.Completed ||
                 other.PaymentMethod == Method ||
                 !matches || answer.IsRisky))
            {
                // Money arrived, but this request can hold only one
                // active payment. Somebody has to refund it.
                payment.Status = PaymentStatusLookup.Cancelled;
                payment.ReviewNote =
                    "SSLCommerz received this money, but the request " +
                    "already has another payment. It should be " +
                    "refunded. " + receipt;

                await NotifyAdminsAsync(request,
                    "Extra online payment to refund",
                    $"Service request #{request.Id} was paid online " +
                    "although it already has another payment.");
                Notify(request.UserId, request,
                    "Extra payment received",
                    $"Request #{request.Id} already had a payment. An " +
                    "administrator was asked to refund the extra one.",
                    "PaymentRejected");
            }
            else if (!matches || answer.IsRisky)
            {
                // Goes to the administrator's verification queue.
                payment.Status = PaymentStatusLookup.Pending;
                payment.ReviewNote =
                    (matches
                        ? "SSLCommerz marked this payment as high risk. "
                        : "The amount SSLCommerz received is different: " +
                          answer.Amount.ToString("N2",
                              CultureInfo.InvariantCulture) +
                          $" {answer.Currency}. ") + receipt;

                await NotifyAdminsAsync(request,
                    "Online payment needs a check",
                    $"The online payment for service request " +
                    $"#{request.Id} is in the verification queue.");
                Notify(request.UserId, request,
                    "Payment is being checked",
                    $"Your online payment for request #{request.Id} " +
                    "was received. An administrator will check it.",
                    "PaymentSubmitted");
            }
            else
            {
                if (other != null)
                {
                    // An unverified offline reference. The online
                    // payment is proven, so it takes its place.
                    other.Status = PaymentStatusLookup.Cancelled;
                    other.ReviewNote =
                        "Replaced by a confirmed online payment.";
                    await _db.SaveChangesAsync();

                    await NotifyAdminsAsync(request,
                        "Offline reference replaced",
                        $"Service request #{request.Id} was paid online " +
                        "while an offline reference was waiting. Check " +
                        "that the resident did not pay twice.");
                }

                payment.Status = PaymentStatusLookup.Completed;
                payment.PaidAt = DateTime.UtcNow;
                payment.ReviewNote = receipt;

                string amount = payment.Amount.ToString(
                    "N2", CultureInfo.InvariantCulture);

                Notify(request.UserId, request,
                    "Payment received",
                    $"Your online payment of {amount} BDT for request " +
                    $"#{request.Id} is complete.",
                    "PaymentVerified");
                Notify(request.ServiceProvider.UserId, request,
                    "Resident paid online",
                    $"The resident paid {amount} BDT for service " +
                    $"request #{request.Id}.",
                    "PaymentVerified");

                if (request.Status is
                    ServiceRequestStatusLookup.Cancelled or
                    ServiceRequestStatusLookup.Rejected)
                {
                    await NotifyAdminsAsync(request,
                        "Closed request was paid",
                        $"Service request #{request.Id} was already " +
                        "closed when the online payment arrived. " +
                        "Decide whether to refund it.");
                }
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        // ==========================================
        // HELPERS
        // ==========================================
        private Task<PaymentTransaction?> LoadAsync(
            string transactionId)
        {
            return _db.PaymentTransactions
                .Include(x => x.ServiceRequest)
                    .ThenInclude(x => x.ServiceProvider)
                .FirstOrDefaultAsync(x =>
                    x.PaymentMethod == Method &&
                    x.GatewayTransactionId == transactionId);
        }

        // A note is written only once money has arrived.
        private static bool IsSettled(PaymentTransaction payment)
        {
            return payment.ReviewNote != null ||
                payment.Status is
                    PaymentStatusLookup.Pending or
                    PaymentStatusLookup.Completed or
                    PaymentStatusLookup.Refunded;
        }

        // Somebody else saved first, or SQL Server stopped one of
        // two waiting requests (1205). EF can wrap either of them.
        private static bool IsConflict(Exception? ex)
        {
            return ex != null &&
                (ex is DbUpdateException or
                    Microsoft.Data.SqlClient.SqlException
                    { Number: 1205 } ||
                 IsConflict(ex.InnerException));
        }

        private static string Receipt(SslCommerzPayment answer)
        {
            string text = string.IsNullOrWhiteSpace(answer.CardType)
                ? "Paid through SSLCommerz"
                : $"Paid with {answer.CardType}";

            if (!string.IsNullOrWhiteSpace(answer.BankTransactionId))
                text += $", bank transaction {answer.BankTransactionId}";

            return text.Length > 300 ? text[..300] : text;
        }

        private static OnlinePaymentResultDto Map(
            PaymentTransaction payment)
        {
            return new OnlinePaymentResultDto
            {
                ServiceRequestId = payment.ServiceRequestId,
                Status = payment.Status,
                Note = payment.ReviewNote
            };
        }

        private void Notify(int userId, ServiceRequest request,
            string title, string message, string type)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = userId,
                IssueId = request.IssueId,
                Title = title,
                Message = message,
                NotificationType = type,
                CreatedAt = DateTime.UtcNow
            });
        }

        private async Task NotifyAdminsAsync(
            ServiceRequest request, string title, string message)
        {
            var admins = await _db.Users
                .AsNoTracking()
                .Where(x => x.IsActive &&
                    x.Role == UserRoleLookup.Admin)
                .Select(x => x.Id)
                .ToListAsync();

            foreach (int id in admins)
                Notify(id, request, title, message, "PaymentSubmitted");
        }
    }
}
