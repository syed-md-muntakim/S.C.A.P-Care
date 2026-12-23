using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartClinic.Web.Models;

public enum VisitStatus { Draft = 0, Finalized = 1 }

/// <summary>The EMR entry for one visit. A doctor edits it as a Draft; once Finalized it is locked and the patient can see it.</summary>
public class VisitRecord : BaseEntity
{
    public int? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    public string PatientId { get; set; } = string.Empty;
    public ApplicationUser? Patient { get; set; }

    public string DoctorId { get; set; } = string.Empty;
    public ApplicationUser? Doctor { get; set; }

    public DateOnly VisitDate { get; set; }
    public VisitStatus Status { get; set; } = VisitStatus.Draft;
    public DateTime? FinalizedAt { get; set; }

    [StringLength(300)] public string? ChiefComplaint { get; set; }
    [StringLength(2000)] public string? HistoryOfIllness { get; set; }
    [StringLength(2000)] public string? Examination { get; set; }
    [StringLength(500)] public string? Diagnosis { get; set; }
    [StringLength(2000)] public string? TreatmentPlan { get; set; }
    [StringLength(1000)] public string? Advice { get; set; }
    public DateOnly? FollowUpDate { get; set; }

    // vitals
    public int? SystolicBp { get; set; }
    public int? DiastolicBp { get; set; }
    public int? HeartRate { get; set; }
    public decimal? TemperatureC { get; set; }
    public decimal? WeightKg { get; set; }
    public decimal? HeightCm { get; set; }
    public int? OxygenSaturation { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    [NotMapped]
    public decimal? Bmi => WeightKg is > 0 && HeightCm is > 0
        ? Math.Round(WeightKg.Value / ((HeightCm.Value / 100m) * (HeightCm.Value / 100m)), 1)
        : null;
}
