using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SmartClinic.Web.ViewModels;

public class FeedbackFilter
{
    public string? DoctorId { get; set; }
    public string? PatientId { get; set; }          // set by the service for patients
    public int? Rating { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Q { get; set; }
    /// <summary>Admin only: visible | hidden | all (default all).</summary>
    public string? Visibility { get; set; }
    public bool? Hidden { get; set; }               // set by the service from Visibility
    public int Take { get; set; } = 200;
}

public class FeedbackFormViewModel
{
    public int AppointmentId { get; set; }

    [Range(1, 5, ErrorMessage = "Please choose 1 to 5 stars.")] public int Rating { get; set; }
    [StringLength(1000), Display(Name = "Your comment")] public string? Comment { get; set; }
    [Display(Name = "Hide my name from the doctor")] public bool IsAnonymous { get; set; }

    // filled by the service, never posted back
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public DateOnly Date { get; set; }
    public bool IsEdit { get; set; }
}

public class FeedbackListItem
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public DateOnly VisitDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? DoctorReply { get; set; }
    public DateTime? RepliedAt { get; set; }
    public bool IsHidden { get; set; }
    public string? HiddenReason { get; set; }
    public bool CanEdit { get; set; }
    public bool CanReply { get; set; }
    public bool CanModerate { get; set; }
}

public class RateableVisit
{
    public int AppointmentId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public DateOnly Date { get; set; }
}

public class FeedbackIndexViewModel
{
    public string Role { get; set; } = string.Empty;
    public FeedbackFilter Filter { get; set; } = new();
    public List<FeedbackListItem> Items { get; set; } = new();
    public double Average { get; set; }
    public int Count { get; set; }
    public int[] Distribution { get; set; } = new int[5];
    public List<SelectListItem> Doctors { get; set; } = new();
    public List<RateableVisit> Pending { get; set; } = new();
}
