namespace SmartClinic.Web.Reporting;

/// <summary>Which filters a report accepts (drives the form on the Reports page).</summary>
[Flags]
public enum ReportInputs { None = 0, DateRange = 1, SingleDate = 2, Status = 4, Doctor = 8 }

public sealed record ReportDefinition(
    string Key, string Title, string Description, string Icon, string[] Roles, ReportInputs Inputs,
    string[]? StatusOptions = null, bool ListedOnHub = true, int Order = 0);

/// <summary>Everything a report may be filtered by. Unused fields are ignored.</summary>
public class ReportParams
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public DateOnly? Date { get; set; }
    public string? Status { get; set; }
    public string? DoctorId { get; set; }
    public string? Q { get; set; }
    public int? Id { get; set; }
}

/// <summary>Who is exporting: providers use it to scope the data (a patient only ever gets their own records).</summary>
public sealed record ReportContext(string UserId, string Role, string DisplayName);

public sealed record ReportFile(byte[] Content, string ContentType, string FileName);

public enum ReportError { NotFound, Forbidden, Invalid }

public sealed class ReportException : Exception
{
    public ReportError Kind { get; }
    public ReportException(ReportError kind, string message) : base(message) => Kind = kind;
}

/// <summary>One report type. Add a class implementing this (and register it) to make a new report exportable.</summary>
public interface IReportProvider
{
    ReportDefinition Definition { get; }
    Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx);
}

/// <summary>Turns a ReportDocument into a file format.</summary>
public interface IReportRenderer
{
    ExportFormat Format { get; }
    string ContentType { get; }
    string Extension { get; }
    byte[] Render(ReportDocument document);
}

public interface IReportExportService
{
    IReadOnlyList<ReportDefinition> ListFor(string role);
    Task<ReportFile> ExportAsync(string key, ExportFormat format, ReportParams p, ReportContext ctx);

    /// <summary>For other features (for example the Sprint 4 prescription): build a ReportDocument and render it directly.</summary>
    ReportFile Render(ReportDocument document, ExportFormat format);
}

public static class ReportLimits
{
    /// <summary>Safety cap so one export can never load an unbounded number of rows into memory.</summary>
    public const int MaxRows = 5000;
    public static string CapNote => $"Showing the first {MaxRows:N0} records. Narrow the filters to see the rest.";
}
