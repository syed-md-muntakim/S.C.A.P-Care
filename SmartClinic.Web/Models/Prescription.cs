using System.ComponentModel.DataAnnotations;

namespace SmartClinic.Web.Models;

// Cancelled = 2 is used in a database index filter: do not renumber.
public enum PrescriptionStatus { Draft = 0, Issued = 1, Cancelled = 2 }
public enum InteractionSeverity { Minor = 0, Moderate = 1, Major = 2, Contraindicated = 3 }

/// <summary>
/// One interaction rule between two groups of drugs. TermsA and TermsB are comma separated generic names; a prescribed drug
/// belongs to a group when its generic name (or brand name) contains one of the terms. Admin can edit the rules.
/// </summary>
public class DrugInteraction : BaseEntity
{
    [Required, StringLength(80)] public string GroupA { get; set; } = string.Empty;
    [Required, StringLength(600)] public string TermsA { get; set; } = string.Empty;
    [Required, StringLength(80)] public string GroupB { get; set; } = string.Empty;
    [Required, StringLength(600)] public string TermsB { get; set; } = string.Empty;
    public InteractionSeverity Severity { get; set; } = InteractionSeverity.Moderate;
    [Required, StringLength(500)] public string Effect { get; set; } = string.Empty;
    [StringLength(500)] public string? Management { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Sprint 4 #15: an e-prescription written from an EMR visit. Issued prescriptions are locked.</summary>
public class Prescription : BaseEntity
{
    [Required, StringLength(30)] public string PrescriptionNumber { get; set; } = string.Empty;

    public int VisitRecordId { get; set; }
    public VisitRecord? VisitRecord { get; set; }

    public string PatientId { get; set; } = string.Empty;
    public ApplicationUser? Patient { get; set; }

    public string DoctorId { get; set; } = string.Empty;
    public ApplicationUser? Doctor { get; set; }

    public PrescriptionStatus Status { get; set; } = PrescriptionStatus.Draft;
    public DateOnly? IssuedDate { get; set; }
    public DateTime? IssuedAt { get; set; }

    [StringLength(1000)] public string? Notes { get; set; }

    /// <summary>The warnings that were shown when it was issued (kept for the record).</summary>
    [StringLength(3000)] public string? WarningSummary { get; set; }
    /// <summary>Required when a Major or Contraindicated warning was acknowledged.</summary>
    [StringLength(500)] public string? OverrideReason { get; set; }
    [StringLength(300)] public string? CancelReason { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<PrescriptionItem> Items { get; set; } = new List<PrescriptionItem>();
}

public class PrescriptionItem : BaseEntity
{
    public int PrescriptionId { get; set; }
    public Prescription? Prescription { get; set; }

    /// <summary>Set when the drug was picked from the clinic's medicine inventory; free text drugs leave it empty.</summary>
    public int? MedicineId { get; set; }
    public Medicine? Medicine { get; set; }

    [Required, StringLength(150)] public string DrugName { get; set; } = string.Empty;
    [StringLength(150)] public string? GenericName { get; set; }
    [StringLength(80)] public string? Strength { get; set; }
    [StringLength(60)] public string? DosageForm { get; set; }

    [Required, StringLength(60)] public string Dose { get; set; } = string.Empty;
    [Required, StringLength(60)] public string Frequency { get; set; } = string.Empty;
    public int DurationDays { get; set; }
    [StringLength(150)] public string? Instructions { get; set; }
}
