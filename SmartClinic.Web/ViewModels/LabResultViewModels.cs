using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

public class LabResultLineInput
{
    public int ItemId { get; set; }
    [StringLength(100)] public string? ResultValue { get; set; }
    [StringLength(30)] public string? ResultUnit { get; set; }
    [StringLength(100)] public string? ReferenceRange { get; set; }
    public LabResultFlag ResultFlag { get; set; }
    [StringLength(300)] public string? ResultRemarks { get; set; }

    // display only (not posted)
    public string? TestCode { get; set; }
    public string? TestName { get; set; }
}

public class LabResultFileInfo
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public int SizeBytes { get; set; }
    public string SizeText => SizeBytes >= 1024 * 1024 ? $"{SizeBytes / 1024d / 1024d:0.0} MB" : $"{Math.Max(1, SizeBytes / 1024)} KB";
}

public class LabResultFormViewModel
{
    public int OrderId { get; set; }
    public string? Number { get; set; }
    public string? PatientName { get; set; }
    public bool IsUpdate { get; set; }
    public List<LabResultLineInput> Lines { get; set; } = new();
    public List<Microsoft.AspNetCore.Http.IFormFile>? NewFiles { get; set; }
    [ValidateNever] public List<LabResultFileInfo> Files { get; set; } = new();
}

public class LabResultsView
{
    public int OrderId { get; set; }
    public LabOrderStatus Status { get; set; }
    public List<LabResultLineInput> Lines { get; set; } = new();
    public List<LabResultFileInfo> Files { get; set; } = new();
    public string? DoctorComment { get; set; }
    public DateTime? UploadedAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
    /// <summary>The viewer may read the values and open the files.</summary>
    public bool Visible { get; set; }
    public bool CanEnter { get; set; }
    public bool CanRelease { get; set; }
    public bool HasValues => Lines.Any(l => !string.IsNullOrWhiteSpace(l.ResultValue));
}
