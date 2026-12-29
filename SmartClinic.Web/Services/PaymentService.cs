using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public sealed record CheckoutResult(bool Success, string? Error = null, string? RedirectUrl = null);
public sealed record PaymentOutcome(bool Success, string Message, int? PaymentId = null);

public interface IPaymentService
{
    Task<CheckoutResult> StartCheckoutAsync(int invoiceId, string patientId, string baseUrl);
    Task<PaymentOutcome> ConfirmReturnAsync(int paymentId, string patientId);
    Task CancelReturnAsync(int paymentId, string patientId);
    Task<bool> HandleWebhookAsync(string payload, string? signatureHeader);
    Task<ReceiptViewModel?> GetReceiptAsync(int paymentId, string userId, string role);
    Task<int?> LatestReceiptIdForInvoiceAsync(int invoiceId, string userId, string role);
    Task<PaymentsIndexViewModel> GetIndexAsync(PaymentFilter filter, string userId, string role);
}

/// <summary>
/// Sprint 3 #12. The patient pays an unpaid invoice on Stripe Checkout (hosted page, test mode). We never see card data.
/// When the patient comes back, the server asks Stripe whether the session is really paid (the browser is never trusted),
/// then marks the invoice Paid and issues a receipt. The optional webhook does the same, so a closed browser tab cannot lose a payment.
/// </summary>
public class PaymentService : IPaymentService
{
    public const string OnlineMethod = "Online (Stripe)";

    private readonly IPaymentRepository _payments;
    private readonly IInvoiceRepository _invoices;
    private readonly IStripeGateway _stripe;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAppEmailSender _email;
    private readonly IConfiguration _cfg;
    private readonly ILogger<PaymentService> _log;

    public PaymentService(IPaymentRepository payments, IInvoiceRepository invoices, IStripeGateway stripe,
        UserManager<ApplicationUser> users, IAppEmailSender email, IConfiguration cfg, ILogger<PaymentService> log)
    {
        _payments = payments; _invoices = invoices; _stripe = stripe; _users = users; _email = email; _cfg = cfg; _log = log;
    }

    // Default: charge in BDT, exactly the bill (1:1). To charge in USD instead set Stripe:Currency = usd and Stripe:BdtPerUnit (BDT per 1 USD).
    private string Currency => string.IsNullOrWhiteSpace(_cfg["Stripe:Currency"]) ? "bdt" : _cfg["Stripe:Currency"]!.Trim().ToLowerInvariant();

    // Stripe's smallest charge. The real value depends on your Stripe settlement currency; override with Stripe:MinimumCharge if needed.
    private decimal MinimumCharge
    {
        get
        {
            var configured = _cfg.GetValue<decimal?>("Stripe:MinimumCharge") ?? 0m;
            return configured > 0 ? configured : Currency == "bdt" ? 60m : 0.50m;
        }
    }
    private decimal Rate => Currency == "bdt" ? 1m : Math.Max(0.0001m, _cfg.GetValue<decimal?>("Stripe:BdtPerUnit") ?? 120m);

    // ------------------------------------------------------------------ 1. start
    public async Task<CheckoutResult> StartCheckoutAsync(int invoiceId, string patientId, string baseUrl)
    {
        if (_stripe.ConfigProblem is { } problem)
        {
            _log.LogError("Stripe is not usable: {Problem}", problem);
            return new(false, "Online payment is not set up: " + problem);
        }

        var inv = await _invoices.GetAsync(invoiceId, track: false);
        if (inv is null || inv.PatientId != patientId) return new(false, "Invoice not found.");
        if (inv.Status != InvoiceStatus.Unpaid || inv.TotalPayable <= 0) return new(false, "This invoice cannot be paid online.");

        var charged = Math.Round(inv.TotalPayable / Rate, 2, MidpointRounding.AwayFromZero);
        if (charged < MinimumCharge) return new(false, $"This amount is below the minimum for online payment ({MinimumCharge:0.##} {Currency.ToUpperInvariant()}). Please pay at the clinic reception.");

        // an earlier unfinished attempt is replaced by this one
        foreach (var old in await _payments.PendingForInvoiceAsync(inv.Id)) old.Status = PaymentStatus.Cancelled;

        var payment = new Payment
        {
            InvoiceId = inv.Id, PatientId = patientId, Amount = inv.TotalPayable, Currency = Currency, ChargedAmount = charged
        };
        _payments.Add(payment);
        await _payments.SaveAsync();      // we need the payment id for the return links

        var patient = await _users.FindByIdAsync(patientId);
        var email = patient?.Email is { } e && !e.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ? e : null;

        try
        {
            var session = await _stripe.CreateCheckoutSessionAsync(new StripeCheckoutRequest(
                payment.Id, $"Smart Clinic invoice {inv.InvoiceNumber}", $"Smart Clinic invoice {inv.InvoiceNumber}", Currency,
                (long)Math.Round(charged * 100m, MidpointRounding.AwayFromZero), email,
                $"{baseUrl}/Payments/Return?paymentId={payment.Id}", $"{baseUrl}/Payments/Cancelled?paymentId={payment.Id}"));

            if (string.IsNullOrEmpty(session.Url)) throw new PaymentGatewayException("Stripe did not return a payment page.");
            payment.StripeSessionId = session.Id;
            await _payments.SaveAsync();
            return new(true, null, session.Url);
        }
        catch (Exception ex) when (ex is PaymentGatewayException or HttpRequestException or TaskCanceledException)
        {
            _log.LogError(ex, "Could not start Stripe checkout for invoice {Invoice}", inv.InvoiceNumber);
            payment.Status = PaymentStatus.Failed;
            payment.FailureReason = Trim(ex.Message, 300);
            await _payments.SaveAsync();
            return new(false, "Stripe could not open the payment page: " + Trim(ex.Message, 300));
        }
    }

    // ------------------------------------------------------------------ 2. the patient comes back from Stripe
    public async Task<PaymentOutcome> ConfirmReturnAsync(int paymentId, string patientId)
    {
        var p = await _payments.GetAsync(paymentId, track: true);
        if (p is null || p.PatientId != patientId) return new(false, "Payment not found.");
        if (p.Status == PaymentStatus.Succeeded) return new(true, "Payment received. Thank you!", p.Id);
        if (string.IsNullOrEmpty(p.StripeSessionId)) return new(false, "This payment was never started.", p.Id);

        try { return await ApplyAsync(p, await _stripe.GetSessionAsync(p.StripeSessionId)); }
        catch (Exception ex) when (ex is PaymentGatewayException or HttpRequestException or TaskCanceledException)
        {
            _log.LogError(ex, "Could not verify payment {Id}", p.Id);
            return new(false, "We could not confirm the payment yet. If money was taken it will show in My Payments shortly.", p.Id);
        }
    }

    public async Task CancelReturnAsync(int paymentId, string patientId)
    {
        var p = await _payments.GetAsync(paymentId, track: true);
        if (p is null || p.PatientId != patientId || p.Status != PaymentStatus.Pending) return;
        p.Status = PaymentStatus.Cancelled;
        await _payments.SaveAsync();
    }

    // ------------------------------------------------------------------ 3. webhook (Stripe calls us)
    public async Task<bool> HandleWebhookAsync(string payload, string? signatureHeader)
    {
        var evt = _stripe.VerifyWebhook(payload, signatureHeader);
        if (evt is null) return false;
        if (string.IsNullOrEmpty(evt.ObjectId)) return true;

        if (evt.Type is "checkout.session.completed" or "checkout.session.async_payment_succeeded" or "checkout.session.expired")
        {
            var p = await _payments.GetBySessionAsync(evt.ObjectId);
            if (p is null) return true;                                   // not one of ours
            try { await ApplyAsync(p, await _stripe.GetSessionAsync(evt.ObjectId)); }   // always ask Stripe: the payload is only a hint
            catch (Exception ex) when (ex is PaymentGatewayException or HttpRequestException or TaskCanceledException)
            {
                _log.LogError(ex, "Webhook could not verify session {Session}", evt.ObjectId);
                return false;                                             // Stripe will retry later
            }
        }
        return true;
    }

    /// <summary>The single place where Stripe's answer changes our data. Safe to call again and again.</summary>
    private async Task<PaymentOutcome> ApplyAsync(Payment p, StripeSessionInfo s)
    {
        if (p.Status == PaymentStatus.Succeeded) return new(true, "Payment received. Thank you!", p.Id);

        if (s.PaymentStatus is "paid" or "no_payment_required") return await MarkSucceededAsync(p, s);

        if (s.Status == "expired")
        {
            if (p.Status == PaymentStatus.Pending) { p.Status = PaymentStatus.Cancelled; await _payments.SaveAsync(); }
            return new(false, "The payment session expired. Please try again.", p.Id);
        }
        return new(false, "The payment was not completed.", p.Id);
    }

    private async Task<PaymentOutcome> MarkSucceededAsync(Payment p, StripeSessionInfo s)
    {
        var inv = await _invoices.GetAsync(p.InvoiceId, track: true);

        p.Status = PaymentStatus.Succeeded;
        p.PaidAt = ClinicTime.Now;
        p.StripePaymentIntentId = s.PaymentIntentId;
        p.CardBrand = s.CardBrand; p.CardLast4 = s.CardLast4;
        p.ReceiptNumber = await _payments.NextReceiptNumberAsync(ClinicTime.Today);

        if (inv is not null && inv.Status == InvoiceStatus.Unpaid && inv.TotalPayable == p.Amount)
        {
            inv.Status = InvoiceStatus.Paid; inv.PaidAt = p.PaidAt;
            inv.PaymentMethod = OnlineMethod; inv.PaymentReference = p.ReceiptNumber;
        }
        else
        {   // the money was taken, but the invoice changed meanwhile (paid at the desk, cancelled or edited): staff must act
            p.Notes = "Payment received, but the invoice was no longer unpaid for the same amount. Check it and refund in the Stripe dashboard if needed.";
        }

        try { await _payments.SaveAsync(); }
        catch (DbUpdateException ex)
        {
            if (await _payments.IsSucceededAsync(p.Id)) return new(true, "Payment received. Thank you!", p.Id);   // the webhook got there first
            _log.LogError(ex, "Could not record payment {Id}", p.Id);
            return new(false, "The payment was taken but could not be recorded yet. Please open My Payments in a moment.", p.Id);
        }

        await EmailReceiptAsync(p);
        return new(true, "Payment received. Thank you!", p.Id);
    }

    private async Task EmailReceiptAsync(Payment p)
    {
        try
        {
            var to = p.Patient?.Email ?? (await _users.FindByIdAsync(p.PatientId))?.Email;
            if (string.IsNullOrWhiteSpace(to)) return;
            var number = p.Invoice?.InvoiceNumber ?? "your invoice";
            await _email.SendAsync(to, $"Payment receipt {p.ReceiptNumber}",
                $"<p>Hello {System.Net.WebUtility.HtmlEncode(p.Patient?.FullName ?? "Patient")},</p>" +
                $"<p>We received your payment of <strong>{p.Amount.Money()}</strong> for invoice {System.Net.WebUtility.HtmlEncode(number)}.</p>" +
                $"<p>Receipt number: <strong>{p.ReceiptNumber}</strong>. You can view or download the receipt under My Payments.</p><p>Smart Clinic</p>");
        }
        catch (Exception ex) { _log.LogWarning(ex, "Receipt e-mail for payment {Id} failed", p.Id); }   // the receipt is still in the app
    }

    // ------------------------------------------------------------------ receipts and lists
    public async Task<ReceiptViewModel?> GetReceiptAsync(int paymentId, string userId, string role)
    {
        var p = await _payments.GetAsync(paymentId, track: false);
        if (p is null || p.Status != PaymentStatus.Succeeded || string.IsNullOrEmpty(p.ReceiptNumber)) return null;
        if (role != Roles.Admin && p.PatientId != userId) return null;

        var inv = p.Invoice;
        return new ReceiptViewModel
        {
            PaymentId = p.Id, ReceiptNumber = p.ReceiptNumber, PaidAt = p.PaidAt ?? ClinicTime.FromUtc(p.CreatedAt),
            PatientName = p.Patient?.FullName ?? "Patient", PatientUserName = p.Patient?.UserName,
            InvoiceId = p.InvoiceId, InvoiceNumber = inv?.InvoiceNumber ?? "-",
            Subtotal = inv?.Subtotal ?? p.Amount, DiscountAmount = inv?.DiscountAmount ?? 0, InsuranceAmount = inv?.InsuranceAmount ?? 0,
            Amount = p.Amount, Currency = p.Currency.ToUpperInvariant(), ChargedAmount = p.ChargedAmount,
            CardText = CardText(p), Reference = p.StripePaymentIntentId, Notes = role == Roles.Admin ? p.Notes : null,
            IsAdmin = role == Roles.Admin
        };
    }

    public async Task<int?> LatestReceiptIdForInvoiceAsync(int invoiceId, string userId, string role)
    {
        var p = await _payments.LatestSucceededForInvoiceAsync(invoiceId);
        if (p is null || (role != Roles.Admin && p.PatientId != userId)) return null;
        return p.Id;
    }

    public async Task<PaymentsIndexViewModel> GetIndexAsync(PaymentFilter f, string userId, string role)
    {
        f.PatientId = role == Roles.Patient ? userId : null;
        var list = await _payments.SearchAsync(f);
        return new PaymentsIndexViewModel
        {
            Role = role, Filter = f,
            TotalCollected = list.Where(p => p.Status == PaymentStatus.Succeeded).Sum(p => p.Amount),
            Items = list.Select(p => new PaymentListItem
            {
                Id = p.Id, ReceiptNumber = p.ReceiptNumber, InvoiceId = p.InvoiceId, InvoiceNumber = p.Invoice?.InvoiceNumber ?? "-",
                PatientName = p.Patient?.FullName ?? "Patient", Amount = p.Amount, Status = p.Status,
                CreatedAt = p.CreatedAt, PaidAt = p.PaidAt, CardText = CardText(p)
            }).ToList()
        };
    }

    private static string? CardText(Payment p) =>
        string.IsNullOrEmpty(p.CardLast4) ? null : $"{Capitalize(p.CardBrand ?? "Card")} ending {p.CardLast4}";

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];
}
