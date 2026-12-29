using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

// ---------------------------------------------------------------- catalog
public class LabTestFilter
{
    public string? Q { get; set; }
    public string? Category { get; set; }
    public string? SampleType { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool? Fasting { get; set; }              // null = any, true = fasting required, false = no fasting
    public string? Sort { get; set; }               // category (default) | name | price | price_desc | turnaround
    public bool IncludeInactive { get; set; }       // admin only
    public int? VisitId { get; set; }               // set when ordering from an EMR visit
}

public class LabTestItem
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string SampleType { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public int TurnaroundHours { get; set; }
    public bool RequiresFasting { get; set; }
    public bool IsActive { get; set; }
}

public class LabCatalogViewModel
{
    public LabTestFilter Filter { get; set; } = new();
    public List<LabTestItem> Items { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<string> SampleTypes { get; set; } = new();
    public bool CanOrder { get; set; }
    public bool CanManage { get; set; }
}

public class LabTestFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(20)] public string Code { get; set; } = string.Empty;
    [Required, StringLength(150), Display(Name = "Test name")] public string Name { get; set; } = string.Empty;
    [Required, StringLength(60)] public string Category { get; set; } = string.Empty;
    [Required, StringLength(40), Display(Name = "Sample type")] public string SampleType { get; set; } = "Blood";
    [StringLength(500)] public string? Description { get; set; }
    [Range(0, 10000000, ErrorMessage = "Enter a price of 0 or more.")] public decimal Price { get; set; }
    [Range(1, 720, ErrorMessage = "Turnaround must be between 1 and 720 hours."), Display(Name = "Turnaround (hours)")] public int TurnaroundHours { get; set; } = 24;
    [Display(Name = "Fasting required")] public bool RequiresFasting { get; set; }
    [Display(Name = "Offered (active)")] public bool IsActive { get; set; } = true;

    public List<string> Categories { get; set; } = new();
    public List<string> SampleTypes { get; set; } = new();
}

// ---------------------------------------------------------------- ordering
public class LabOrderFormViewModel
{
    [Required(ErrorMessage = "Select a patient."), Display(Name = "Patient")] public string? PatientId { get; set; }
    public int? VisitId { get; set; }
    public int? AppointmentId { get; set; }

    [Display(Name = "Priority")] public LabPriority Priority { get; set; } = LabPriority.Routine;
    [StringLength(500), Display(Name = "Clinical notes (optional)")] public string? ClinicalNotes { get; set; }

    public List<int> TestIds { get; set; } = new();

    // filled by the service, never posted back
    public List<LabTestItem> Tests { get; set; } = new();
    public decimal Total { get; set; }
    public string? PatientName { get; set; }
    public bool PatientLocked { get; set; }
    public List<SelectListItem> Patients { get; set; } = new();
}

public class LabOrderFilter
{
    public LabOrderStatus? Status { get; set; }
    public string? Q { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? PatientId { get; set; }      // used internally to scope a patient's own list
    public string? DoctorId { get; set; }       // used internally to scope a doctor's own list
    public int Take { get; set; } = 200;
}

public class LabOrderListItem
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string? DoctorName { get; set; }
    public DateTime OrderedAt { get; set; }
    public LabOrderStatus Status { get; set; }
    public LabPriority Priority { get; set; }
    public int TestCount { get; set; }
    public string TestNames { get; set; } = string.Empty;
    public decimal Total { get; set; }
}

public class LabOrdersViewModel
{
    public string Role { get; set; } = string.Empty;
    public LabOrderFilter Filter { get; set; } = new();
    public List<LabOrderListItem> Items { get; set; } = new();
}

public class LabLineView
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string SampleType { get; set; } = string.Empty;
    public decimal Price { get; set; }
}

public class LabOrderDetailsViewModel
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public LabOrderStatus Status { get; set; }
    public LabPriority Priority { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string? PatientUserName { get; set; }
    public string? DoctorName { get; set; }
    public DateTime OrderedAt { get; set; }
    public DateTime? SampleCollectedAt { get; set; }
    public string? ClinicalNotes { get; set; }
    public int? VisitRecordId { get; set; }
    public decimal Total { get; set; }
    public List<LabLineView> Items { get; set; } = new();
    public string Role { get; set; } = string.Empty;
    public bool CanCollect { get; set; }
    public bool CanCancel { get; set; }
    public LabResultsView? Results { get; set; }
}
