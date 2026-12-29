using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

public static class PrescriptionOptions
{
    public static readonly string[] Frequencies =
    {
        "Once daily (OD)", "Twice daily (BD)", "Three times daily (TDS)", "Four times daily (QDS)",
        "Every 8 hours", "Every 12 hours", "At bedtime", "As needed (SOS)", "Once weekly"
    };
}

public class PrescriptionFilter
{
    public string? DoctorId { get; set; }
    public string? PatientId { get; set; }
    public bool IssuedOnly { get; set; }
    public PrescriptionStatus? Status { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Q { get; set; }
    public int Take { get; set; } = 200;
}

public class PrescriptionItemInput
{
    public int? MedicineId { get; set; }
    [Required(ErrorMessage = "Enter the medicine."), StringLength(150), Display(Name = "Medicine")] public string DrugName { get; set; } = string.Empty;
    [StringLength(150)] public string? GenericName { get; set; }
    [StringLength(80)] public string? Strength { get; set; }
    [StringLength(60)] public string? DosageForm { get; set; }
    [Required(ErrorMessage = "Enter the dose."), StringLength(60)] public string Dose { get; set; } = string.Empty;
    [Required(ErrorMessage = "Choose how often."), StringLength(60)] public string Frequency { get; set; } = string.Empty;
    [Range(1, 365, ErrorMessage = "Duration must be 1 to 365 days.")] public int DurationDays { get; set; } = 5;
    [StringLength(150)] public string? Instructions { get; set; }
}

public class PrescriptionFormViewModel
{
    public int? Id { get; set; }
    public int VisitId { get; set; }

    [StringLength(1000), Display(Name = "Advice / notes for the patient")] public string? Notes { get; set; }
    public List<PrescriptionItemInput> Items { get; set; } = new();

    [Display(Name = "I have reviewed the serious warnings and want to continue")] public bool Acknowledge { get; set; }
    [StringLength(500), Display(Name = "Reason for continuing")] public string? OverrideReason { get; set; }

    // filled by the service, never posted back
    [ValidateNever] public PatientBanner Patient { get; set; } = new();
    public string? Number { get; set; }
    public DateOnly VisitDate { get; set; }
    public string? Diagnosis { get; set; }
}

public class PrescriptionLine
{
    public string DrugName { get; set; } = string.Empty;
    public string? GenericName { get; set; }
    public string? Strength { get; set; }
    public string? DosageForm { get; set; }
    public string Dose { get; set; } = string.Empty;
    public string Frequency { get; set; } = string.Empty;
    public int DurationDays { get; set; }
    public string? Instructions { get; set; }
}

public class PrescriptionDetailsViewModel
{
    public int Id { get; set; }
    public string Role { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public PrescriptionStatus Status { get; set; }
    public DateOnly? IssuedDate { get; set; }
    public PatientBanner Patient { get; set; } = new();
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public int VisitId { get; set; }
    public DateOnly VisitDate { get; set; }
    public string? Diagnosis { get; set; }
    public string? Notes { get; set; }
    public string? WarningSummary { get; set; }
    public string? OverrideReason { get; set; }
    public string? CancelReason { get; set; }
    public List<PrescriptionLine> Items { get; set; } = new();
    public bool CanEdit { get; set; }
    public bool CanCancel { get; set; }
}

public class PrescriptionListItem
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public DateOnly? Date { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public string Medicines { get; set; } = string.Empty;
    public PrescriptionStatus Status { get; set; }
}

public class PrescriptionIndexViewModel
{
    public string Role { get; set; } = string.Empty;
    public PrescriptionFilter Filter { get; set; } = new();
    public List<PrescriptionListItem> Items { get; set; } = new();
}

public class MedicineOption
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? GenericName { get; set; }
    public string? Strength { get; set; }
    public string? DosageForm { get; set; }
    public bool InStock { get; set; }
}

// ---------------------------------------------------------------- interaction check (also the JSON used by the form)
public class CheckRequest
{
    public int VisitId { get; set; }
    public int? PrescriptionId { get; set; }
    public List<PrescriptionItemInput> Items { get; set; } = new();
}

public class InteractionWarning
{
    public InteractionSeverity Severity { get; set; }
    public string SeverityText => Severity.ToString();
    public string DrugA { get; set; } = string.Empty;
    public string DrugB { get; set; } = string.Empty;
    public string Effect { get; set; } = string.Empty;
    public string? Management { get; set; }
    /// <summary>One of the two drugs is a medicine from an earlier prescription that is probably still being taken.</summary>
    public bool WithCurrentMedicine { get; set; }
}

public class InteractionReport
{
    public List<InteractionWarning> Interactions { get; set; } = new();
    public List<string> Allergies { get; set; } = new();
    public List<string> Duplicates { get; set; } = new();
    public bool RequiresOverride => Allergies.Count > 0 || Interactions.Any(i => i.Severity >= InteractionSeverity.Major);
    public bool HasAny => Allergies.Count > 0 || Duplicates.Count > 0 || Interactions.Count > 0;
}

// ---------------------------------------------------------------- admin: rule list
public class DrugRuleFormViewModel
{
    public int? Id { get; set; }
    [Required, StringLength(80), Display(Name = "First group name")] public string GroupA { get; set; } = string.Empty;
    [Required, StringLength(600), Display(Name = "First group drugs (generic names, comma separated)")] public string TermsA { get; set; } = string.Empty;
    [Required, StringLength(80), Display(Name = "Second group name")] public string GroupB { get; set; } = string.Empty;
    [Required, StringLength(600), Display(Name = "Second group drugs (generic names, comma separated)")] public string TermsB { get; set; } = string.Empty;
    public InteractionSeverity Severity { get; set; } = InteractionSeverity.Moderate;
    [Required, StringLength(500), Display(Name = "What happens")] public string Effect { get; set; } = string.Empty;
    [StringLength(500), Display(Name = "What to do")] public string? Management { get; set; }
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
}

public class DrugRulesViewModel
{
    public string? Q { get; set; }
    public InteractionSeverity? Severity { get; set; }
    public bool IncludeInactive { get; set; }
    public List<DrugInteraction> Items { get; set; } = new();
}
