using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartClinic.Web.Models;

// Cancelled = 2 is used in a database index filter: do not renumber.
public enum InvoiceStatus { Unpaid = 0, Paid = 1, Cancelled = 2 }
public enum InvoiceItemCategory { Consultation = 0, LabTest = 1, Medicine = 2, Procedure = 3, BedCharge = 4, Other = 5 }
public enum DiscountType { None = 0, Percent = 1, Fixed = 2 }
public enum InsuranceClaimStatus { None = 0, Pending = 1, Settled = 2 }

/// <summary>
/// A bill for one patient. Totals are calculated by InvoiceCalculator and stored, so an issued invoice never
/// changes when prices or rules change later. The Sprint 3 online payment feature can mark it Paid.
/// </summary>
public class Invoice : BaseEntity
{
    [Required, StringLength(30)] public string InvoiceNumber { get; set; } = string.Empty;

    public string PatientId { get; set; } = string.Empty;
    public ApplicationUser? Patient { get; set; }

    /// <summary>Optional: invoices can also be raised for lab, bed or other services without a visit.</summary>
    public int? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    public string? DoctorId { get; set; }
    public ApplicationUser? Doctor { get; set; }

    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Unpaid;

    // ---- discount
    public DiscountType DiscountType { get; set; } = DiscountType.None;
    public decimal DiscountValue { get; set; }
    [StringLength(200)] public string? DiscountReason { get; set; }

    // ---- insurance (insurer pays Coverage% of the amount after discount, up to the limit if one is set)
    [StringLength(100)] public string? InsuranceProvider { get; set; }
    [StringLength(60)] public string? InsurancePolicyNumber { get; set; }
    public decimal InsuranceCoveragePercent { get; set; }
    public decimal? InsuranceCoverageLimit { get; set; }
    public InsuranceClaimStatus InsuranceStatus { get; set; } = InsuranceClaimStatus.None;

    // ---- calculated totals (stored)
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal InsuranceAmount { get; set; }
    /// <summary>What the patient pays: subtotal - discount - insurance.</summary>
    public decimal TotalPayable { get; set; }

    // ---- patient payment
    public DateTime? PaidAt { get; set; }
    [StringLength(30)] public string? PaymentMethod { get; set; }
    [StringLength(100)] public string? PaymentReference { get; set; }

    [StringLength(300)] public string? Notes { get; set; }
    public string? CreatedById { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
}

public class InvoiceItem : BaseEntity
{
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public InvoiceItemCategory Category { get; set; } = InvoiceItemCategory.Other;
    [Required, StringLength(200)] public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }

    [NotMapped] public decimal LineTotal => Quantity * UnitPrice;
}
