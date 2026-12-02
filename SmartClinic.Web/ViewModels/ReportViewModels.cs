using Microsoft.AspNetCore.Mvc.Rendering;
using SmartClinic.Web.Reporting;

namespace SmartClinic.Web.ViewModels;

public class ReportHubViewModel
{
    public string Role { get; set; } = string.Empty;
    public string Today { get; set; } = string.Empty;
    public List<ReportDefinition> Reports { get; set; } = new();
    public List<SelectListItem> Doctors { get; set; } = new();
}

/// <summary>Model for the _ExportButtons partial: an "Export" dropdown (PDF / Excel) for a report with fixed filters.</summary>
public sealed record ExportLinks(string Key, IReadOnlyDictionary<string, string?>? Params = null, string Label = "Export");
