using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CivicSense.Web.UI.Controllers;

[Authorize]
public sealed class OnlinePaymentsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IOnlinePaymentService _payments;
    private readonly SslCommerzSettings _settings;
    private readonly ILogger<OnlinePaymentsController> _logger;

    public OnlinePaymentsController(
        ApplicationDbContext db,
        IPermissionService permissions,
        IOnlinePaymentService payments,
        SslCommerzSettings settings,
        ILogger<OnlinePaymentsController> logger)
    {
        _db = db;
        _permissions = permissions;
        _payments = payments;
        _settings = settings;
        _logger = logger;
    }

    // ============================================
    // RESIDENT: GO TO THE SSLCOMMERZ PAGE
    // ============================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> Start(int requestId)
    {
        var id = await PayerAsync(requestId);

        if (id == null || !_settings.IsConfigured)
            return NotFound();

        try
        {
            return Redirect(await _payments.StartAsync(
                requestId,
                id.Value,
                Url.Action(nameof(Return), null, null,
                    Request.Scheme)!,
                Uri.CheckHostName(Request.Host.Host) ==
                        UriHostNameType.Dns &&
                    Request.Host.Host != "localhost"
                    ? Url.Action(nameof(Notify), null, null,
                        Request.Scheme)
                    : null));
        }
        catch (ValidationException ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        catch (SslCommerzException ex)
        {
            _logger.LogWarning(ex,
                "SSLCommerz payment could not start.");

            TempData["ErrorMessage"] =
                "The payment page could not be opened. No money " +
                "was taken. Please try again in a few minutes.";
        }

        return History(requestId);
    }

    // ============================================
    // THE BROWSER COMES BACK FROM SSLCOMMERZ
    // ============================================

    // SSLCommerz posts from its own site, so there is no login
    // cookie or form token here. Nothing in the post is believed:
    // the service asks SSLCommerz about the transaction directly.
    [AcceptVerbs("GET", "POST")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Return(
        [FromForm(Name = "tran_id")] string? transactionId,
        [FromForm(Name = "val_id")] string? validationId)
    {
        try
        {
            var result = await _payments.ConfirmAsync(
                transactionId, validationId);

            if (result != null)
            {
                ShowResult(result);
                return History(result.ServiceRequestId);
            }
        }
        catch (SslCommerzException ex)
        {
            _logger.LogWarning(ex,
                "SSLCommerz payment could not be confirmed.");

            TempData["ErrorMessage"] =
                "SSLCommerz could not confirm the payment yet. " +
                "Open the payment and choose Check payment.";
        }

        return RedirectToAction("Index", "ResidentPayments");
    }

    // ============================================
    // SSLCOMMERZ REPORTS A PAYMENT ITSELF (IPN)
    // ============================================

    [HttpPost]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Notify(
        [FromForm(Name = "tran_id")] string? transactionId,
        [FromForm(Name = "val_id")] string? validationId)
    {
        try
        {
            await _payments.ConfirmAsync(transactionId, validationId);
            return Ok();
        }
        catch (SslCommerzException ex)
        {
            _logger.LogWarning(ex,
                "SSLCommerz notice could not be confirmed.");
            return StatusCode(503);
        }
    }

    // ============================================
    // RESIDENT: ASK AGAIN ABOUT AN OPEN PAYMENT
    // ============================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> Check(int requestId)
    {
        if (await PayerAsync(requestId) == null)
            return NotFound();

        try
        {
            var result =
                await _payments.CheckRequestAsync(requestId);

            if (result != null)
                ShowResult(result);
        }
        catch (SslCommerzException ex)
        {
            _logger.LogWarning(ex,
                "SSLCommerz payment could not be checked.");

            TempData["ErrorMessage"] =
                "SSLCommerz cannot be reached right now. " +
                "Please check again in a few minutes.";
        }

        return History(requestId);
    }

    private void ShowResult(OnlinePaymentResultDto result)
    {
        switch (result.Status)
        {
            case PaymentStatusLookup.Completed:
                TempData["SuccessMessage"] =
                    "Payment complete. Thank you.";
                break;
            case PaymentStatusLookup.Pending:
                TempData["SuccessMessage"] =
                    "Your payment was received. An administrator " +
                    "will check it before it is marked complete.";
                break;
            case PaymentStatusLookup.Processing:
                TempData["ErrorMessage"] =
                    "SSLCommerz has not received this payment.";
                break;
            case PaymentStatusLookup.Cancelled
                when result.Note != null:
                TempData["ErrorMessage"] =
                    "This request already had a payment. An " +
                    "administrator was asked to refund the extra one.";
                break;
            case PaymentStatusLookup.Cancelled:
                TempData["ErrorMessage"] =
                    "The payment was cancelled. No payment was recorded.";
                break;
            default:
                TempData["ErrorMessage"] =
                    "The payment did not go through. You can try again.";
                break;
        }
    }

    private IActionResult History(int requestId)
    {
        return RedirectToAction(
            "Details", "PaymentManagement", new { requestId });
    }

    // The signed-in resident, only if this is their own request.
    private async Task<int?> PayerAsync(int requestId)
    {
        if (!int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out int id))
            return null;

        bool own = await _db.ServiceRequests
            .AsNoTracking()
            .AnyAsync(x => x.Id == requestId &&
                x.UserId == id && x.User.IsActive);

        return own && await _permissions.HasPermissionAsync(
            id, PermissionCodes.ServicesViewOwn)
                ? id
                : null;
    }
}
