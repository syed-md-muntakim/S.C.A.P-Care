using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

public class InvoiceFilter
{
    public InvoiceStatus? Status { get; set; }
    public string? Q { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? PatientId { get; set; }      // used internally for the patient's own list
    public int Take { get; set; } = 200;
}

public sealed record InvoiceSummary(decimal BilledThisMonth, decimal CollectedThisMonth, decimal Outstanding, int UnpaidCount, decimal InsurancePending, int InsurancePendingCount);

public class InvoiceListItem
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string? DoctorName { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal InsuranceAmount { get; set; }
    public decimal TotalPayable { get; set; }
    public InvoiceStatus Status { get; set; }
    public InsuranceClaimStatus InsuranceStatus { get; set; }
    public bool IsOverdue { get; set; }
}

public class BillableAppointment
{
    public int AppointmentId { get; set; }
    public string Date { get; set; } = string.Empty;
    public string Time { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public AppointmentStatus Status { get; set; }
}

public class BillingIndexViewModel
{
    public InvoiceFilter Filter { get; set; } = new();
    public InvoiceSummary Summary { get; set; } = new(0, 0, 0, 0, 0, 0);
    public List<InvoiceListItem> Items { get; set; } = new();
    public List<BillableAppointment> Awaiting { get; set; } = new();
}

public class BillingOverviewViewModel
{
    public InvoiceSummary Summary { get; set; } = new(0, 0, 0, 0, 0, 0);
    public List<InvoiceListItem> Recent { get; set; } = new();
}

public class UnpaidInvoicesViewModel
{
    public decimal TotalDue { get; set; }
    public List<InvoiceListItem> Items { get; set; } = new();
}

// ---------------------------------------------------------------- form
public class InvoiceItemInput
{
    public InvoiceItemCategory Category { get; set; } = InvoiceItemCategory.Consultation;

    [Required(ErrorMessage = "Every line needs a description."), StringLength(200)]
    public string Description { get; set; } = string.Empty;

    [Range(1, 1000, ErrorMessage = "Quantity must be between 1 and 1000.")]
    public int Quantity { get; set; } = 1;

    [Range(0, 10000000, ErrorMessage = "Unit price cannot be negative.")]
    public decimal UnitPrice { get; set; }
}

public class InvoiceFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Select a patient."), Display(Name = "Patient")]
    public string? PatientId { get; set; }

    public int? AppointmentId { get; set; }
    public string? DoctorId { get; set; }

    /// <summary>Read-only context shown at the top of the form (patient / visit).</summary>
    public string? PatientName { get; set; }
    public string? VisitSummary { get; set; }
    public string? Number { get; set; }

    [Display(Name = "Due date")] public DateOnly? DueDate { get; set; }

    public List<InvoiceItemInput> Items { get; set; } = new();

    [Display(Name = "Discount")] public DiscountType DiscountType { get; set; } = DiscountType.None;
    [Range(0, 10000000), Display(Name = "Discount value")] public decimal DiscountValue { get; set; }
    [StringLength(200), Display(Name = "Discount reason")] public string? DiscountReason { get; set; }

    [StringLength(100), Display(Name = "Insurance provider")] public string? InsuranceProvider { get; set; }
    [StringLength(60), Display(Name = "Policy number")] public string? InsurancePolicyNumber { get; set; }
    [Range(0, 100), Display(Name = "Coverage (%)")] public decimal InsuranceCoveragePercent { get; set; }
    [Range(0, 100000000), Display(Name = "Coverage limit (optional)")] public decimal? InsuranceCoverageLimit { get; set; }

    [StringLength(300)] public string? Notes { get; set; }

    // dropdown data (filled by the service, never posted back)
    public List<SelectListItem> Patients { get; set; } = new();
    public List<string> Providers { get; set; } = new();
    public bool PatientLocked => Id is not null || AppointmentId is not null;
}

public class PayInvoiceModel
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Choose a payment method.")] public string Method { get; set; } = "Cash";
    [StringLength(100)] public string? Reference { get; set; }
}

// ---------------------------------------------------------------- details / printable invoice
public class InvoiceLineView
{
    public InvoiceItemCategory Category { get; set; }
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal => Quantity * UnitPrice;
}

public class InvoiceDetailsViewModel
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public InvoiceStatus Status { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public bool IsOverdue { get; set; }

    public string PatientName { get; set; } = string.Empty;
    public string? PatientUserName { get; set; }
    public string? PatientPhone { get; set; }
    public string? DoctorName { get; set; }
    public string? VisitSummary { get; set; }

    public List<InvoiceLineView> Items { get; set; } = new();

    public DiscountType DiscountType { get; set; }
    public decimal DiscountValue { get; set; }
    public string? DiscountReason { get; set; }

    public string? InsuranceProvider { get; set; }
    public string? InsurancePolicyNumber { get; set; }
    public decimal InsuranceCoveragePercent { get; set; }
    public decimal? InsuranceCoverageLimit { get; set; }
    public InsuranceClaimStatus InsuranceStatus { get; set; }

    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal InsuranceAmount { get; set; }
    public decimal TotalPayable { get; set; }

    public string? PaidAt { get; set; }
    public string? PaymentMethod { get; set; }
    public string? PaymentReference { get; set; }
    public string? Notes { get; set; }

    public bool CanManage { get; set; }          // admin
}
