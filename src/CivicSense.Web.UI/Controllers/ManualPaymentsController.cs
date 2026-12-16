
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers;

public sealed class ManualPaymentSubmitPage
{
    public ServiceRequest Request { get; set; } = null!;

    public List<PaymentTransaction> History { get; set; }
        = new();

    public bool CanSubmit { get; set; }
}

[Authorize]
public sealed class ManualPaymentsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IPermissionService _permissions;

    private static readonly string[] AllowedMethods =
    {
        "Bank Transfer",
        "bKash",
        "Nagad"
    };

    public ManualPaymentsController(
        ApplicationDbContext db,
        IPermissionService permissions)
    {
        _db = db;
        _permissions = permissions;
    }

    private int? ActorId()
    {
        return int.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var id) && id > 0
                ? id
                : null;
    }

    private Task<bool> ActiveActorAsync(
        int id, bool admin = false)
    {
        return _db.Users.AsNoTracking().AnyAsync(x =>
            x.Id == id &&
            x.IsActive &&
            (!admin || x.Role == UserRoleLookup.Admin));
    }

    private async Task<bool> CanPayAsync(
        int actorId, ServiceRequest request)
    {
        return request.UserId == actorId &&
            await _permissions.HasPermissionAsync(
                actorId,
                PermissionCodes.ServicesViewOwn);
    }

    private static bool EligibleForPayment(
        ServiceRequest request)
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

    private IActionResult PaymentHistory(int requestId)
    {
        return RedirectToAction(
            "Details",
            "PaymentManagement",
            new { requestId });
    }

    // ============================================
    // RESIDENT: SUBMIT PAGE
    // ============================================

    [HttpGet]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> Submit(int requestId)
    {
        var id = ActorId();

        if (id == null ||
            !await ActiveActorAsync(id.Value))
            return Forbid();

        var request = await _db.ServiceRequests
            .AsNoTracking()
            .Include(x => x.ServiceProvider)
            .Include(x => x.Quotation)
            .FirstOrDefaultAsync(x => x.Id == requestId);

        if (request == null)
            return NotFound();

        if (!await CanPayAsync(id.Value, request))
            return NotFound();

        var history = await _db.PaymentTransactions
            .AsNoTracking()
            .Where(x => x.ServiceRequestId == requestId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();

        bool canSubmit =
            EligibleForPayment(request) &&
            !history.Any(x =>
                x.Status == PaymentStatusLookup.Pending ||
                x.Status == PaymentStatusLookup.Completed);

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return View(new ManualPaymentSubmitPage
        {
            Request = request,
            History = history,
            CanSubmit = canSubmit
        });
    }

    // ============================================
    // RESIDENT: SAVE PAYMENT CLAIM
    // ============================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> Submit(
        int requestId,
        string? paymentMethod,
        string? reference)
    {
        var id = ActorId();

        if (id == null ||
            !await ActiveActorAsync(id.Value))
            return Forbid();

        paymentMethod = paymentMethod?.Trim();
        reference = reference?.Trim();

        if (!AllowedMethods.Contains(paymentMethod) ||
            string.IsNullOrWhiteSpace(reference) ||
            reference.Length > 100 ||
            !Regex.IsMatch(
                reference,
                @"^[A-Za-z0-9][A-Za-z0-9 ._/-]{5,99}$"))
        {
            TempData["ErrorMessage"] =
                "Select a valid payment method and enter " +
                "a transaction reference (6-100 characters).";

            return RedirectToAction(
                nameof(Submit), new { requestId });
        }

        // Prevent two simultaneous submissions from
        // creating multiple active payment claims.
        await using var transaction =
            await _db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        var request = await _db.ServiceRequests
            .Include(x => x.Quotation)
            .FirstOrDefaultAsync(x => x.Id == requestId);

        if (request == null)
            return NotFound();

        if (!await CanPayAsync(id.Value, request))
            return NotFound();

        if (!EligibleForPayment(request))
        {
            TempData["ErrorMessage"] =
                "An accepted, positive quotation and an " +
                "eligible service status are required.";

            return RedirectToAction(
                nameof(Submit), new { requestId });
        }

        bool alreadyActive =
            await _db.PaymentTransactions.AnyAsync(x =>
                x.ServiceRequestId == requestId &&
                (x.Status == PaymentStatusLookup.Pending ||
                 x.Status == PaymentStatusLookup.Completed));

        if (alreadyActive)
        {
            TempData["ErrorMessage"] =
                "A payment is already pending verification " +
                "or has been completed.";

            return PaymentHistory(requestId);
        }

        // An accepted quotation is the authoritative
        // amount. The Resident cannot submit a price.
        var payment = new PaymentTransaction
        {
            ServiceRequestId = request.Id,
            Amount = request.Quotation!.Amount,
            Currency = "BDT",
            PaymentMethod = paymentMethod!,
            GatewayTransactionId = reference,
            Status = PaymentStatusLookup.Pending,
            SubmittedByUserId = id.Value,
            CreatedAt = DateTime.UtcNow,
            PaidAt = null
        };

        _db.PaymentTransactions.Add(payment);

        // Notify active administrators.
        var admins = await _db.Users
            .AsNoTracking()
            .Where(x =>
                x.IsActive &&
                x.Role == UserRoleLookup.Admin)
            .Select(x => x.Id)
            .ToListAsync();

        foreach (int adminId in admins)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = adminId,
                IssueId = request.IssueId,
                Title = "Payment verification requested",
                Message =
                    $"Service request #{request.Id} has " +
                    "a new payment reference awaiting review.",
                NotificationType = "PaymentSubmitted",
                CreatedAt = DateTime.UtcNow
            });
        }

        try
        {
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(
                "This payment may already be recorded. " +
                "Reload payment history before retrying.");
        }

        TempData["SuccessMessage"] =
            "Payment reference submitted. " +
            "It is pending independent Admin verification.";

        return PaymentHistory(requestId);
    }

    // ============================================
    // ADMIN: PENDING VERIFICATION QUEUE
    // ============================================

    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Queue()
    {
        var id = ActorId();

        if (id == null ||
            !await ActiveActorAsync(id.Value, true))
            return Forbid();

        var pending = await _db.PaymentTransactions
            .AsNoTracking()
            .Include(x => x.ServiceRequest)
                .ThenInclude(x => x.User)
            .Include(x => x.ServiceRequest)
                .ThenInclude(x => x.ServiceProvider)
            .Include(x => x.ServiceRequest)
                .ThenInclude(x => x.Quotation)
            .Where(x =>
                x.Status == PaymentStatusLookup.Pending)
            .OrderBy(x => x.CreatedAt)
            .Take(100)
            .ToListAsync();

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return View(pending);
    }

    // ============================================
    // ADMIN: APPROVE OR REJECT
    // ============================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Review(
        int paymentId,
        string? decision,
        string? reviewNote,
        string? rowVersion,
        bool confirmedExternally = false)
    {
        var id = ActorId();

        if (id == null ||
            !await ActiveActorAsync(id.Value, true))
            return Forbid();

        reviewNote = reviewNote?.Trim();

        if (decision != "approve" && decision != "reject")
            return BadRequest("Invalid review decision.");

        if (reviewNote?.Length > 500)
            return BadRequest("Review note is too long.");

        if (decision == "approve" && !confirmedExternally)
        {
            TempData["ErrorMessage"] =
                "Confirm that you independently verified " +
                "the payment before approving it.";

            return RedirectToAction(nameof(Queue));
        }

        if (decision == "reject" &&
            (string.IsNullOrWhiteSpace(reviewNote) ||
             reviewNote.Length < 10))
        {
            TempData["ErrorMessage"] =
                "Provide a rejection reason of at least " +
                "10 characters.";

            return RedirectToAction(nameof(Queue));
        }

        byte[] expectedVersion;

        try
        {
            expectedVersion = Convert.FromBase64String(
                rowVersion ?? "");
        }
        catch (FormatException)
        {
            return BadRequest("Invalid review version.");
        }

        if (expectedVersion.Length != 8)
            return BadRequest("Invalid review version.");

        var payment = await _db.PaymentTransactions
            .Include(x => x.ServiceRequest)
                .ThenInclude(x => x.Quotation)
            .FirstOrDefaultAsync(x => x.Id == paymentId);

        if (payment == null)
            return NotFound();

        if (payment.Status != PaymentStatusLookup.Pending ||
            !payment.RowVersion.SequenceEqual(expectedVersion))
        {
            return Conflict(
                "This payment has changed. Reload the queue.");
        }

        if (decision == "approve")
        {
            var quote = payment.ServiceRequest.Quotation;

            if (quote == null ||
                quote.Status != ServiceQuotation.Accepted ||
                quote.Amount != payment.Amount ||
                payment.ServiceRequest.Status is
                    ServiceRequestStatusLookup.Cancelled or
                    ServiceRequestStatusLookup.Rejected)
            {
                TempData["ErrorMessage"] =
                    "Payment and accepted quotation do not " +
                    "match, or the request is no longer eligible.";

                return RedirectToAction(nameof(Queue));
            }
        }

        var now = DateTime.UtcNow;

        payment.Status = decision == "approve"
            ? PaymentStatusLookup.Completed
            : PaymentStatusLookup.Failed;

        payment.PaidAt = decision == "approve"
            ? now
            : null;

        payment.ReviewedByUserId = id.Value;
        payment.ReviewedAt = now;
        payment.ReviewNote = reviewNote;

        _db.Notifications.Add(new Notification
        {
            UserId = payment.ServiceRequest.UserId,
            IssueId = payment.ServiceRequest.IssueId,
            Title = decision == "approve"
                ? "Payment verified"
                : "Payment reference rejected",
            Message = decision == "approve"
                ? $"Your payment for request " +
                  $"#{payment.ServiceRequestId} was " +
                  "marked verified by an administrator."
                : $"Your payment reference for request " +
                  $"#{payment.ServiceRequestId} was rejected. " +
                  "Please review your payment history.",
            NotificationType = decision == "approve"
                ? "PaymentVerified"
                : "PaymentRejected",
            CreatedAt = now
        });

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(
                "Another administrator already reviewed " +
                "this payment. Reload the queue.");
        }
        catch (DbUpdateException)
        {
            return Conflict(
                "The review could not be saved. " +
                "Reload the queue and check its status.");
        }

        TempData["SuccessMessage"] =
            decision == "approve"
                ? "Payment verified and Resident notified."
                : "Reference rejected and Resident notified.";

        return RedirectToAction(nameof(Queue));
    }
}

