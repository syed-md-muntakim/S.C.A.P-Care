using System.ComponentModel.DataAnnotations;

namespace SmartClinic.Web.Models;

// Completed is reserved for the Sprint 4 result upload workflow.
// Completed is reserved for the Sprint 4 result upload workflow.
// Do not renumber (stored as numbers). Sprint 4 flow: Ordered -> SampleCollected -> ResultsUploaded (waiting for the doctor's review) -> Completed (released to the patient).
public enum LabOrderStatus { Ordered = 0, SampleCollected = 1, Completed = 2, Cancelled = 3, ResultsUploaded = 4 }
public enum LabResultFlag { None = 0, Normal = 1, Low = 2, High = 3, Critical = 4 }
public enum LabPriority { Routine = 0, Urgent = 1 }

/// <summary>A test the clinic offers (the catalog). Admin manages it; everyone can filter it.</summary>
public class LabTest : BaseEntity
{
    [Required, StringLength(20)] public string Code { get; set; } = string.Empty;
    [Required, StringLength(150)] public string Name { get; set; } = string.Empty;
    [Required, StringLength(60)] public string Category { get; set; } = string.Empty;
    [Required, StringLength(40)] public string SampleType { get; set; } = "Blood";
    [StringLength(500)] public string? Description { get; set; }
    public decimal Price { get; set; }
    public int TurnaroundHours { get; set; } = 24;
    public bool RequiresFasting { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>One order of one or more tests for one patient. Prices are copied onto the items so old orders never change.</summary>
public class LabOrder : BaseEntity
{
    [Required, StringLength(30)] public string OrderNumber { get; set; } = string.Empty;

    public string PatientId { get; set; } = string.Empty;
    public ApplicationUser? Patient { get; set; }

    /// <summary>Ordering doctor (null when the front desk orders).</summary>
    public string? DoctorId { get; set; }
    public ApplicationUser? Doctor { get; set; }

    public int? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    /// <summary>Set when the order is placed from an EMR visit.</summary>
    public int? VisitRecordId { get; set; }
    public VisitRecord? VisitRecord { get; set; }

    public LabOrderStatus Status { get; set; } = LabOrderStatus.Ordered;
    public LabPriority Priority { get; set; } = LabPriority.Routine;
    [StringLength(500)] public string? ClinicalNotes { get; set; }

    public DateTime OrderedAt { get; set; }
    public DateTime? SampleCollectedAt { get; set; }
    public decimal TotalAmount { get; set; }
    public string? OrderedById { get; set; }

    // ---- Sprint 4 #8 result upload workflow
    public DateTime? ResultsUploadedAt { get; set; }
    public string? ResultsUploadedById { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public string? ReviewedById { get; set; }
    [StringLength(1000)] public string? DoctorComment { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<LabOrderItem> Items { get; set; } = new List<LabOrderItem>();
}

public class LabOrderItem : BaseEntity
{
    public int LabOrderId { get; set; }
    public LabOrder? LabOrder { get; set; }

    public int LabTestId { get; set; }
    public LabTest? LabTest { get; set; }

    [Required, StringLength(20)] public string TestCode { get; set; } = string.Empty;
    [Required, StringLength(150)] public string TestName { get; set; } = string.Empty;
    [StringLength(40)] public string SampleType { get; set; } = string.Empty;
    public decimal Price { get; set; }

    // ---- Sprint 4 #8 result (entered by the laboratory)
    [StringLength(100)] public string? ResultValue { get; set; }
    [StringLength(30)] public string? ResultUnit { get; set; }
    [StringLength(100)] public string? ReferenceRange { get; set; }
    public LabResultFlag ResultFlag { get; set; } = LabResultFlag.None;
    [StringLength(300)] public string? ResultRemarks { get; set; }
}

/// <summary>A scanned or PDF lab report. The file itself is kept in the database, so it survives redeploys and is covered by backups.</summary>
public class LabResultFile : BaseEntity
{
    public int LabOrderId { get; set; }
    public LabOrder? LabOrder { get; set; }

    [Required, StringLength(200)] public string FileName { get; set; } = string.Empty;
    [Required, StringLength(100)] public string ContentType { get; set; } = string.Empty;
    public int SizeBytes { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
    public string? UploadedById { get; set; }
}
