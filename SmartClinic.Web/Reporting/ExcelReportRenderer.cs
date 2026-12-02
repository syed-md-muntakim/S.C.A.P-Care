using ClosedXML.Excel;

namespace SmartClinic.Web.Reporting;

/// <summary>Excel output with ClosedXML. Numbers and dates are written as real values (so the sheet can be summed and sorted).</summary>
public sealed class ExcelReportRenderer : IReportRenderer
{
    private const string Brand = "#3b0764";
    private const string Soft = "#f5f3ff";

    public ExportFormat Format => ExportFormat.Excel;
    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public string Extension => ".xlsx";

    public byte[] Render(ReportDocument doc)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add(SheetName(doc.Title));
        ws.PageSetup.PageOrientation = doc.Landscape ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;

        var widths = new List<double>();
        void Track(int col, string text)
        {
            while (widths.Count < col) widths.Add(8);
            widths[col - 1] = Math.Max(widths[col - 1], Math.Min(text.Length + 2, 60));
        }

        var row = 1;

        // ---- title block
        var title = ws.Cell(row, 1);
        title.SetValue("Smart Clinic - " + doc.Title);
        title.Style.Font.Bold = true; title.Style.Font.FontSize = 14;
        row++;
        if (!string.IsNullOrWhiteSpace(doc.Subtitle)) { ws.Cell(row, 1).SetValue(doc.Subtitle); ws.Cell(row, 1).Style.Font.Bold = true; row++; }
        ws.Cell(row, 1).SetValue("Generated " + doc.GeneratedAt.ToString("dd MMM yyyy HH:mm") + " by " + doc.GeneratedBy);
        ws.Cell(row, 1).Style.Font.FontColor = XLColor.Gray;
        row += 2;

        // ---- details (label / value)
        foreach (var d in doc.Details)
        {
            ws.Cell(row, 1).SetValue(d.Label); ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 2).SetValue(d.Value);
            Track(1, d.Label); Track(2, d.Value);
            row++;
        }
        if (doc.Details.Count > 0) row++;

        // ---- sections
        foreach (var s in doc.Sections)
        {
            if (!string.IsNullOrWhiteSpace(s.Heading))
            {
                var h = ws.Cell(row, 1);
                h.SetValue(s.Heading); h.Style.Font.Bold = true; h.Style.Font.FontSize = 12;
                h.Style.Font.FontColor = XLColor.FromHtml(Brand);
                row++;
            }

            if (s.Table is { } table)
            {
                for (var c = 0; c < table.Columns.Count; c++)
                {
                    var cell = ws.Cell(row, c + 1);
                    cell.SetValue(table.Columns[c].Header);
                    cell.Style.Font.Bold = true; cell.Style.Font.FontColor = XLColor.White;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml(Brand);
                    if (table.Columns[c].IsNumeric) cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    Track(c + 1, table.Columns[c].Header);
                }
                row++;

                var shade = false;
                foreach (var data in table.Rows)
                {
                    for (var c = 0; c < table.Columns.Count; c++)
                    {
                        var value = c < data.Length ? data[c] : null;
                        var cell = ws.Cell(row, c + 1);
                        Write(cell, value, table.Columns[c].Type);
                        if (shade) cell.Style.Fill.BackgroundColor = XLColor.FromHtml(Soft);
                        Track(c + 1, ReportFormat.Display(value, table.Columns[c].Type));
                    }
                    shade = !shade; row++;
                }

                if (table.TotalsRow is { } totals)
                {
                    for (var c = 0; c < table.Columns.Count; c++)
                    {
                        var cell = ws.Cell(row, c + 1);
                        Write(cell, c < totals.Length ? totals[c] : null, table.Columns[c].Type);
                        cell.Style.Font.Bold = true;
                        cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                    }
                    row++;
                }
            }

            foreach (var l in s.Lines)
            {
                var label = ws.Cell(row, 1); var value = ws.Cell(row, 2);
                label.SetValue(l.Label); value.SetValue(l.Value);
                value.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                if (l.Emphasis) { label.Style.Font.Bold = true; value.Style.Font.Bold = true; }
                Track(1, l.Label); Track(2, l.Value);
                row++;
            }

            if (!string.IsNullOrWhiteSpace(s.Note))
            {
                ws.Cell(row, 1).SetValue(s.Note); ws.Cell(row, 1).Style.Font.Italic = true; row++;
            }
            row++;
        }

        if (!string.IsNullOrWhiteSpace(doc.Footer))
        {
            ws.Cell(row, 1).SetValue(doc.Footer); ws.Cell(row, 1).Style.Font.Italic = true;
        }

        // explicit widths (AdjustToContents needs system fonts, which a server may not have)
        for (var i = 0; i < widths.Count; i++) ws.Column(i + 1).Width = widths[i];

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Write(IXLCell cell, object? value, ColumnType type)
    {
        switch (value)
        {
            case null:
                break;
            case decimal d:
                cell.SetValue((double)d);
                cell.Style.NumberFormat.Format = type == ColumnType.Money ? "#,##0.00" : "0.##";
                break;
            case double d:
                cell.SetValue(d); cell.Style.NumberFormat.Format = "0.##";
                break;
            case int i:
                cell.SetValue(i); cell.Style.NumberFormat.Format = "0";
                break;
            case long l:
                cell.SetValue((double)l); cell.Style.NumberFormat.Format = "0";
                break;
            case DateOnly d:
                cell.SetValue(d.ToDateTime(TimeOnly.MinValue)); cell.Style.NumberFormat.Format = "dd mmm yyyy";
                break;
            case DateTime dt:
                cell.SetValue(dt); cell.Style.NumberFormat.Format = type == ColumnType.Date ? "dd mmm yyyy" : "dd mmm yyyy hh:mm";
                break;
            case TimeOnly t:
                cell.SetValue(t.ToTimeSpan()); cell.Style.NumberFormat.Format = "hh:mm";
                break;
            case bool b:
                cell.SetValue(b);
                break;
            default:
                cell.SetValue(value.ToString() ?? string.Empty);   // text stays text (never interpreted as a formula)
                break;
        }
    }

    private static string SheetName(string title)
    {
        var cleaned = new string(title.Where(ch => !"[]:*?/\\".Contains(ch)).ToArray()).Trim();
        if (cleaned.Length == 0) cleaned = "Report";
        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }
}
