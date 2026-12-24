using System.ComponentModel.DataAnnotations;

namespace SmartClinic.Web.Models;

public enum NotificationChannel { Email = 0, Sms = 1 }
public enum NotificationKind { Confirmation = 0, Reminder = 1, FinalReminder = 2 }
public enum NotificationStatus { Pending = 0, Sent = 1, Failed = 2 }

/// <summary>One email or SMS about one appointment. The unique index (appointment, kind, channel) guarantees a message is never sent twice.</summary>
public class NotificationLog : BaseEntity
{
    public int AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    public NotificationChannel Channel { get; set; }
    public NotificationKind Kind { get; set; }
    public NotificationStatus Status { get; set; } = NotificationStatus.Pending;

    [Required, StringLength(256)] public string Recipient { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public DateTime? SentAt { get; set; }
    [StringLength(300)] public string? Error { get; set; }
}
