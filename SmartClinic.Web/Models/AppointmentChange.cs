using System.ComponentModel.DataAnnotations;

namespace SmartClinic.Web.Models;

public enum AppointmentChangeKind { Rescheduled = 0, Cancelled = 1, NoShow = 2 }

/// <summary>Sprint 4 #6: one line in the history of an appointment (who moved or cancelled it, when, and which policy rule applied).</summary>
public class AppointmentChange : BaseEntity
{
    public int AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    public AppointmentChangeKind Kind { get; set; }
    public string? ChangedById { get; set; }
    [StringLength(20)] public string ChangedByRole { get; set; } = string.Empty;

    public DateOnly FromDate { get; set; }
    public TimeOnly FromStart { get; set; }
    public DateOnly? ToDate { get; set; }
    public TimeOnly? ToStart { get; set; }

    [StringLength(300)] public string? Reason { get; set; }

    /// <summary>Changed inside the "free change" window (see Policy:FreeChangeHours).</summary>
    public bool IsLate { get; set; }

    /// <summary>A paid invoice exists and the policy says the money goes back. Admin refunds it and marks it handled.</summary>
    public bool RefundDue { get; set; }
    public DateTime? RefundHandledAt { get; set; }
    public string? RefundHandledById { get; set; }
}
