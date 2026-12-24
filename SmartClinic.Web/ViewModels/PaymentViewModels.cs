using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

public class PaymentFilter
{
    public PaymentStatus? Status { get; set; }
    public string? Q { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? PatientId { get; set; }      // used internally to scope a patient's own list
    public int Take { get; set; } = 200;
}

public class PaymentListItem
{
    public int Id { get; set; }
    public string? ReceiptNumber { get; set; }
    public int InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? CardText { get; set; }
}

public class PaymentsIndexViewModel
{
    public string Role { get; set; } = string.Empty;
    public PaymentFilter Filter { get; set; } = new();
    public List<PaymentListItem> Items { get; set; } = new();
    public decimal TotalCollected { get; set; }
}

public class ReceiptViewModel
{
    public int PaymentId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public DateTime PaidAt { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string? PatientUserName { get; set; }
    public int InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal InsuranceAmount { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public decimal ChargedAmount { get; set; }
    public string? CardText { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public bool IsAdmin { get; set; }
}
