using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

public class AppointmentChangeFilter
{
    public string? DoctorId { get; set; }
    public AppointmentChangeKind? Kind { get; set; }
    public bool RefundPending { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public int Take { get; set; } = 300;
}

public class AppointmentSummary
{
    public int Id { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public ConsultationMode Mode { get; set; }
    public string? Reason { get; set; }
    public int RescheduleCount { get; set; }
}

public class CancelPageViewModel
{
    public AppointmentSummary Appointment { get; set; } = new();
    public string Role { get; set; } = string.Empty;
    public bool IsLate { get; set; }
    public bool ReasonRequired { get; set; }
    /// <summary>What happens to the money, in words.</summary>
    public string? MoneyNote { get; set; }
    public string PolicyNote { get; set; } = string.Empty;
}

public class ReschedulePageViewModel
{
    public AppointmentSummary Appointment { get; set; } = new();
    public string Role { get; set; } = string.Empty;
    public string DoctorId { get; set; } = string.Empty;
    public bool IsLate { get; set; }
    public bool ReasonRequired { get; set; }
    public int? ChangesLeft { get; set; }
    public string MinDate { get; set; } = string.Empty;
    public string MaxDate { get; set; } = string.Empty;
    public string PolicyNote { get; set; } = string.Empty;
}

public class AppointmentChangeItem
{
    public int Id { get; set; }
    public DateTime At { get; set; }
    public AppointmentChangeKind Kind { get; set; }
    public string ChangedByRole { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public DateOnly FromDate { get; set; }
    public TimeOnly FromStart { get; set; }
    public DateOnly? ToDate { get; set; }
    public TimeOnly? ToStart { get; set; }
    public string? Reason { get; set; }
    public bool IsLate { get; set; }
    public bool RefundDue { get; set; }
    public DateTime? RefundHandledAt { get; set; }
}

public class AppointmentChangesViewModel
{
    public string Role { get; set; } = string.Empty;
    public AppointmentChangeFilter Filter { get; set; } = new();
    public List<AppointmentChangeItem> Items { get; set; } = new();
}
