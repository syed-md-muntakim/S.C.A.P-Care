using System.Globalization;
using SmartClinic.Web.Common;

namespace SmartClinic.Web.Reporting;

public enum ExportFormat { Pdf, Excel }
public enum ColumnType { Text, Number, Money, Date, DateTime, Time }

public sealed record ReportColumn(string Header, ColumnType Type = ColumnType.Text, double Weight = 1.0)
{
    public bool IsNumeric => Type is ColumnType.Number or ColumnType.Money;
}

/// <summary>Rows hold typed values (decimal, int, DateOnly, DateTime, TimeOnly, string...). PDF shows them formatted, Excel keeps them as real numbers and dates.</summary>
public sealed class ReportTable
{
    public List<ReportColumn> Columns { get; } = new();
    public List<object?[]> Rows { get; } = new();
    public object?[]? TotalsRow { get; set; }

    public ReportTable AddColumn(string header, ColumnType type = ColumnType.Text, double weight = 1.0)
    {
        Columns.Add(new ReportColumn(header, type, weight));
        return this;
    }

    public ReportTable AddRow(params object?[] cells)
    {
        Rows.Add(cells);
        return this;
    }
}

public sealed record ReportLine(string Label, string Value, bool Emphasis = false);

/// <summary>One block of a report: an optional heading, then a table and/or a list of label/value lines (totals).</summary>
public sealed class ReportSection
{
    public string? Heading { get; set; }
    public ReportTable? Table { get; set; }
    public List<ReportLine> Lines { get; } = new();
    public string? Note { get; set; }
}

/// <summary>
/// The single, format-neutral description of any report, bill, invoice or prescription.
/// Providers build it once; the PDF and Excel renderers both draw it.
/// </summary>
public sealed class ReportDocument
{
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string FileName { get; set; } = "report";
    public bool Landscape { get; set; }
    public List<ReportLine> Details { get; } = new();
    public List<ReportSection> Sections { get; } = new();
    public string? Footer { get; set; }

    // set by the export service
    public string GeneratedBy { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; }
}

public static class ReportFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Display(object? value, ColumnType type) => value switch
    {
        null => string.Empty,
        decimal d => type == ColumnType.Money ? d.ToString("N2", Inv) : d.ToString("0.##", Inv),
        double d => d.ToString("0.##", Inv),
        int i => i.ToString(Inv),
        long l => l.ToString(Inv),
        DateOnly d => d.ToString("dd MMM yyyy", Inv),
        DateTime dt => type == ColumnType.Date ? dt.ToString("dd MMM yyyy", Inv) : dt.ToString("dd MMM yyyy HH:mm", Inv),
        TimeOnly t => t.ToString("HH:mm", Inv),
        bool b => b ? "Yes" : "No",
        _ => value.ToString() ?? string.Empty
    };

    public static string Period(DateOnly? from, DateOnly? to) =>
        from is null && to is null ? "All dates" : $"{from?.Pretty() ?? "Start"} to {to?.Pretty() ?? "today"}";
}
