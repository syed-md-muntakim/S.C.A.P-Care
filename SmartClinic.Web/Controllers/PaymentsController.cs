using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 3 #12: online payment (Stripe Checkout, test mode) and receipts. Patients pay; admin sees every payment.</summary>
[Authorize]
public class PaymentsController : Controller
{
    private readonly IPaymentService _payments;
    private readonly IConfiguration _cfg;

    public PaymentsController(IPaymentService payments, IConfiguration cfg)
    {
        _payments = payments; _cfg = cfg;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Admin) ? Roles.Admin : User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    // ---------------------------------------------------------------- patient: pay an invoice
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> Checkout(int invoiceId)
    {
        var configured = _cfg["Payments:PublicBaseUrl"];
        var baseUrl = (string.IsNullOrWhiteSpace(configured) ? $"{Request.Scheme}://{Request.Host}" : configured.Trim()).TrimEnd('/');
        var r = await _payments.StartCheckoutAsync(invoiceId, UserId, baseUrl);
        if (!r.Success || r.RedirectUrl is null)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction("Details", "Billing", new { id = invoiceId });
        }
        return Redirect(r.RedirectUrl);
    }

    // Stripe sends the browser back here after a successful payment.
    [Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> Return(int paymentId)
    {
        var o = await _payments.ConfirmReturnAsync(paymentId, UserId);
        if (o.Success) { TempData["Success"] = o.Message; return RedirectToAction(nameof(Receipt), new { id = paymentId }); }
        TempData["Error"] = o.Message;
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> Cancelled(int paymentId)
    {
        await _payments.CancelReturnAsync(paymentId, UserId);
        TempData["Error"] = "The payment was cancelled. Your invoice is still unpaid.";
        return RedirectToAction("MyInvoices", "Billing");
    }

    // ---------------------------------------------------------------- receipts and history
    [Authorize(Roles = Roles.Admin + "," + Roles.Patient)]
    public async Task<IActionResult> Index([FromQuery] PaymentFilter filter) => View(await _payments.GetIndexAsync(filter, UserId, Role));

    [Authorize(Roles = Roles.Admin + "," + Roles.Patient)]
    public async Task<IActionResult> Receipt(int id)
    {
        var vm = await _payments.GetReceiptAsync(id, UserId, Role);
        return vm is null ? NotFound() : View(vm);
    }

    // Used by the invoice page: jump to the receipt of an invoice that was paid online.
    [Authorize(Roles = Roles.Admin + "," + Roles.Patient)]
    public async Task<IActionResult> ForInvoice(int invoiceId)
    {
        var id = await _payments.LatestReceiptIdForInvoiceAsync(invoiceId, UserId, Role);
        if (id is null) { TempData["Error"] = "There is no online receipt for this invoice."; return RedirectToAction("Details", "Billing", new { id = invoiceId }); }
        return RedirectToAction(nameof(Receipt), new { id });
    }

    // ---------------------------------------------------------------- Stripe -> us (no login, no anti-forgery: the signature proves the sender)
    [AllowAnonymous, HttpPost, IgnoreAntiforgeryToken]
    public async Task<IActionResult> Webhook()
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var payload = await reader.ReadToEndAsync();
        var ok = await _payments.HandleWebhookAsync(payload, Request.Headers["Stripe-Signature"].ToString());
        return ok ? Ok() : BadRequest();
    }
}
