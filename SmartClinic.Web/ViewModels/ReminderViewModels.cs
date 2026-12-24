using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

public class ReminderFilter
{
    public NotificationStatus? Status { get; set; }
    public NotificationChannel? Channel { get; set; }
    public int Take { get; set; } = 200;
}

public sealed record ReminderSummary(int Sent24h, int Failed24h, int Pending);
public sealed record ReminderRunResult(int Sent, int Failed);

public class ReminderLogItem
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public NotificationChannel Channel { get; set; }
    public NotificationKind Kind { get; set; }
    public NotificationStatus Status { get; set; }
    public string Recipient { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string AppointmentText { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public string? Error { get; set; }
}

public class ReminderIndexViewModel
{
    public ReminderFilter Filter { get; set; } = new();
    public ReminderSummary Summary { get; set; } = new(0, 0, 0);
    public List<ReminderLogItem> Items { get; set; } = new();
    public bool EmailLive { get; set; }
    public string SmsProvider { get; set; } = "Console";
    public string LoggedInEmail { get; set; } = string.Empty;
}
