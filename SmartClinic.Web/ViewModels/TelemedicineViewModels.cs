using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

public class TeleVisitItem
{
    public int AppointmentId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public AppointmentStatus Status { get; set; }
    public string? Reason { get; set; }
    public bool CanJoin { get; set; }
    public string? OpensText { get; set; }
    public bool CanRegenerate { get; set; }
}

public class TeleRoomViewModel
{
    public int AppointmentId { get; set; }
    public string Url { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string MyName { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public DateTime ClosesAt { get; set; }
}

public class TelemedicineIndexViewModel
{
    public string Role { get; set; } = string.Empty;
    public string Scope { get; set; } = "upcoming";
    public List<TeleVisitItem> Items { get; set; } = new();
}
