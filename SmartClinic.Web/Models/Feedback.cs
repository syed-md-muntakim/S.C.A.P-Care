using System.ComponentModel.DataAnnotations;

namespace SmartClinic.Web.Models;

/// <summary>Sprint 4 #14: a patient's rating of one completed appointment (one per appointment).</summary>
public class Feedback : BaseEntity
{
    public int AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    public string PatientId { get; set; } = string.Empty;
    public ApplicationUser? Patient { get; set; }

    public string DoctorId { get; set; } = string.Empty;
    public ApplicationUser? Doctor { get; set; }

    [Range(1, 5)] public int Rating { get; set; }
    [StringLength(1000)] public string? Comment { get; set; }

    /// <summary>When true the doctor sees "Anonymous patient" (admin always sees who wrote it).</summary>
    public bool IsAnonymous { get; set; }

    [StringLength(1000)] public string? DoctorReply { get; set; }
    public DateTime? RepliedAt { get; set; }

    /// <summary>Admin moderation: a hidden review does not count in averages and is not shown to the doctor.</summary>
    public bool IsHidden { get; set; }
    [StringLength(300)] public string? HiddenReason { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
