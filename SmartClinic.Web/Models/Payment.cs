using System.ComponentModel.DataAnnotations;

namespace SmartClinic.Web.Models;

public enum PaymentStatus { Pending = 0, Succeeded = 1, Failed = 2, Cancelled = 3 }

/// <summary>One online payment attempt for an invoice (Stripe Checkout, test mode). A receipt number exists only when it Succeeded.</summary>
public class Payment : BaseEntity
{
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public string PatientId { get; set; } = string.Empty;
    public ApplicationUser? Patient { get; set; }

    [StringLength(20)] public string Provider { get; set; } = "Stripe";
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;

    /// <summary>Amount in clinic money (BDT): what the invoice asked the patient to pay.</summary>
    public decimal Amount { get; set; }
    /// <summary>What Stripe charged, in its own currency (Stripe test mode may not support BDT; see Stripe:Currency).</summary>
    [StringLength(3)] public string Currency { get; set; } = "usd";
    public decimal ChargedAmount { get; set; }

    [StringLength(120)] public string? StripeSessionId { get; set; }
    [StringLength(120)] public string? StripePaymentIntentId { get; set; }

    [StringLength(30)] public string? ReceiptNumber { get; set; }
    [StringLength(30)] public string? CardBrand { get; set; }
    [StringLength(4)] public string? CardLast4 { get; set; }
    public DateTime? PaidAt { get; set; }

    [StringLength(300)] public string? FailureReason { get; set; }
    [StringLength(300)] public string? Notes { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
