using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SmartClinic.Web.Reporting;

/// <summary>PDF output with QuestPDF (Community licence: free for students, individuals and small organisations).</summary>
public sealed class PdfReportRenderer : IReportRenderer
{
    private const string Brand = "#3b0764";
    private const string Soft = "#f5f3ff";
    private const string Grey = "#6b7280";
    private const string Line = "#d1d5db";

    static PdfReportRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;   // never fail on a missing glyph (e.g. a Bangla name)
    }

    public ExportFormat Format => ExportFormat.Pdf;
    public string ContentType => "application/pdf";
    public string Extension => ".pdf";

    public byte[] Render(ReportDocument doc)
    {
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(doc.Landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(t => t.FontSize(9));

                page.Header().Element(c => ComposeHeader(c, doc));
                page.Content().PaddingTop(10).Element(c => ComposeContent(c, doc));
                page.Footer().PaddingTop(6).Row(row =>
                {
                    row.RelativeItem().Text("Generated " + doc.GeneratedAt.ToString("dd MMM yyyy HH:mm") + " by " + doc.GeneratedBy).FontSize(8).FontColor(Grey);
                    row.RelativeItem().AlignRight().DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1)).Text(t =>
                    {
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" of ");
                        t.TotalPages();
                    });
                });
            });
        }).WithMetadata(new DocumentMetadata { Title = doc.Title, Author = "Smart Clinic" });

        return document.GeneratePdf();
    }

    // ---------------------------------------------------------------- header
    private static void ComposeHeader(IContainer c, ReportDocument doc)
    {
        c.Background(Brand).Padding(10).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("Smart Clinic").FontSize(16).Bold().FontColor("#ffffff");
                col.Item().Text("Appointment & Patient Care System").FontSize(8).FontColor("#ffffff");
            });
            row.RelativeItem().AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text(doc.Title).FontSize(14).Bold().FontColor("#ffffff");
                if (!string.IsNullOrWhiteSpace(doc.Subtitle))
                    col.Item().AlignRight().Text(doc.Subtitle).FontSize(9).FontColor("#ffffff");
            });
        });
    }

    // ---------------------------------------------------------------- content
    private static void ComposeContent(IContainer c, ReportDocument doc)
    {
        c.Column(col =>
        {
            col.Spacing(10);
            if (doc.Details.Count > 0) col.Item().Element(x => ComposeDetails(x, doc.Details));
            foreach (var section in doc.Sections) col.Item().Element(x => ComposeSection(x, section));
            if (!string.IsNullOrWhiteSpace(doc.Footer)) col.Item().Text(doc.Footer).FontSize(8).Italic().FontColor(Grey);
        });
    }

    private static void ComposeDetails(IContainer c, List<ReportLine> details)
    {
        c.Table(table =>
        {
            table.ColumnsDefinition(cols =>
            {
                cols.ConstantColumn(95); cols.RelativeColumn(); cols.ConstantColumn(95); cols.RelativeColumn();
            });
            foreach (var d in details)
            {
                table.Cell().PaddingVertical(2).Text(d.Label).FontColor(Grey);
                table.Cell().PaddingVertical(2).Text(d.Value).SemiBold();
            }
            if (details.Count % 2 == 1)
            {
                table.Cell().Text(string.Empty);
                table.Cell().Text(string.Empty);
            }
        });
    }

    private static void ComposeSection(IContainer c, ReportSection s)
    {
        c.Column(col =>
        {
            col.Spacing(4);
            if (!string.IsNullOrWhiteSpace(s.Heading)) col.Item().Text(s.Heading).FontSize(11).Bold().FontColor(Brand);
            if (s.Table is not null) col.Item().Element(x => ComposeTable(x, s.Table));
            if (s.Lines.Count > 0) col.Item().Element(x => ComposeLines(x, s.Lines));
            if (!string.IsNullOrWhiteSpace(s.Note)) col.Item().Text(s.Note).FontSize(8).Italic().FontColor(Grey);
        });
    }

    private static void ComposeTable(IContainer c, ReportTable t)
    {
        c.Table(table =>
        {
            table.ColumnsDefinition(cols =>
            {
                foreach (var column in t.Columns) cols.RelativeColumn((float)column.Weight);
            });

            table.Header(header =>
            {
                foreach (var column in t.Columns)
                {
                    var cell = header.Cell().Background(Brand).Padding(4);
                    if (column.IsNumeric) cell = cell.AlignRight();
                    cell.Text(column.Header).FontSize(8.5f).SemiBold().FontColor("#ffffff");
                }
            });

            var shade = false;
            foreach (var row in t.Rows)
            {
                for (var i = 0; i < t.Columns.Count; i++)
                {
                    var column = t.Columns[i];
                    var cell = table.Cell().Background(shade ? Soft : "#ffffff").BorderBottom(0.5f).BorderColor(Line).Padding(4);
                    if (column.IsNumeric) cell = cell.AlignRight();
                    cell.Text(ReportFormat.Display(i < row.Length ? row[i] : null, column.Type));
                }
                shade = !shade;
            }

            if (t.TotalsRow is { } totals)
            {
                for (var i = 0; i < t.Columns.Count; i++)
                {
                    var column = t.Columns[i];
                    var cell = table.Cell().BorderTop(1).BorderColor(Brand).Padding(4);
                    if (column.IsNumeric) cell = cell.AlignRight();
                    cell.Text(ReportFormat.Display(i < totals.Length ? totals[i] : null, column.Type)).SemiBold();
                }
            }
        });
    }

    private static void ComposeLines(IContainer c, List<ReportLine> lines)
    {
        c.AlignRight().Width(290).Table(table =>
        {
            table.ColumnsDefinition(cols => { cols.RelativeColumn(); cols.ConstantColumn(120); });
            foreach (var l in lines)
            {
                var left = table.Cell().PaddingVertical(3);
                var right = table.Cell().PaddingVertical(3).AlignRight();
                if (l.Emphasis)
                {
                    left = left.BorderTop(1).BorderColor(Brand);
                    right = right.BorderTop(1).BorderColor(Brand);
                }
                var a = left.Text(l.Label);
                var b = right.Text(l.Value);
                if (l.Emphasis) { a.Bold().FontSize(10.5f); b.Bold().FontSize(10.5f); }
            }
        });
    }
}
