using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

/// <summary>The patient facts a doctor wants at the top of every EMR page.</summary>
public class PatientBanner
{
    public string PatientId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public string? Code { get; set; }
    public int? Age { get; set; }
    public string? Gender { get; set; }
    public string? BloodGroup { get; set; }
    public string? Allergies { get; set; }
    public string? ChronicConditions { get; set; }
}

public class VisitHistoryFilter
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Q { get; set; }
}

public class EmrPatientRow
{
    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public string? Code { get; set; }
    public string? Phone { get; set; }
    public int Visits { get; set; }
    public DateOnly? LastVisit { get; set; }
}

public class EmrIndexViewModel
{
    public string? Q { get; set; }
    public List<EmrPatientRow> Patients { get; set; } = new();
}

public class VisitListItem
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public string? ChiefComplaint { get; set; }
    public string? Diagnosis { get; set; }
    public VisitStatus Status { get; set; }
}

public class PatientHistoryViewModel
{
    public PatientBanner Patient { get; set; } = new();
    public VisitHistoryFilter Filter { get; set; } = new();
    public List<VisitListItem> Visits { get; set; } = new();
    public bool IsDoctorView { get; set; }
}

public class VisitFormViewModel
{
    public int Id { get; set; }

    // read-only context (filled by the service, never posted back)
    [ValidateNever] public PatientBanner Patient { get; set; } = new();
    public DateOnly VisitDate { get; set; }
    public string? DoctorName { get; set; }

    [StringLength(300), Display(Name = "Chief complaint")] public string? ChiefComplaint { get; set; }
    [StringLength(2000), Display(Name = "History of present illness")] public string? HistoryOfIllness { get; set; }
    [StringLength(2000), Display(Name = "Examination findings")] public string? Examination { get; set; }
    [StringLength(500)] public string? Diagnosis { get; set; }
    [StringLength(2000), Display(Name = "Treatment plan")] public string? TreatmentPlan { get; set; }
    [StringLength(1000), Display(Name = "Advice to patient")] public string? Advice { get; set; }
    [Display(Name = "Follow-up date")] public DateOnly? FollowUpDate { get; set; }

    [Range(50, 260), Display(Name = "BP systolic")] public int? SystolicBp { get; set; }
    [Range(30, 160), Display(Name = "BP diastolic")] public int? DiastolicBp { get; set; }
    [Range(20, 250), Display(Name = "Heart rate")] public int? HeartRate { get; set; }
    [Range(30, 45), Display(Name = "Temperature (C)")] public decimal? TemperatureC { get; set; }
    [Range(0.5, 500), Display(Name = "Weight (kg)")] public decimal? WeightKg { get; set; }
    [Range(30, 250), Display(Name = "Height (cm)")] public decimal? HeightCm { get; set; }
    [Range(50, 100), Display(Name = "SpO2 (%)")] public int? OxygenSaturation { get; set; }
}

public class VisitLabBrief
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public LabOrderStatus Status { get; set; }
    public string TestNames { get; set; } = string.Empty;
    public DateTime OrderedAt { get; set; }
}

public class VisitRxBrief
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public PrescriptionStatus Status { get; set; }
    public string Medicines { get; set; } = string.Empty;
}

public class VisitDetailsViewModel
{
    public int Id { get; set; }
    public string Role { get; set; } = string.Empty;
    public PatientBanner Patient { get; set; } = new();
    public VisitStatus Status { get; set; }
    public DateOnly VisitDate { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public ConsultationMode? Mode { get; set; }

    public string? ChiefComplaint { get; set; }
    public string? HistoryOfIllness { get; set; }
    public string? Examination { get; set; }
    public string? Diagnosis { get; set; }
    public string? TreatmentPlan { get; set; }
    public string? Advice { get; set; }
    public DateOnly? FollowUpDate { get; set; }

    public int? SystolicBp { get; set; }
    public int? DiastolicBp { get; set; }
    public int? HeartRate { get; set; }
    public decimal? TemperatureC { get; set; }
    public decimal? WeightKg { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? Bmi { get; set; }
    public int? OxygenSaturation { get; set; }

    public List<VisitLabBrief> LabOrders { get; set; } = new();
    public VisitRxBrief? Prescription { get; set; }
    public bool CanWritePrescription { get; set; }
    public bool CanEdit { get; set; }
    public bool CanOrderLab { get; set; }
}
