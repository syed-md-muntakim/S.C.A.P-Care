namespace SmartClinic.Web.Reporting;

public sealed record PrescriptionMedicineLine(string Name, string Dosage, string Frequency, int DurationDays, string? Instructions);

/// <summary>
/// Plain data for one prescription. The Sprint 4 E-Prescription feature maps its own entity into this record, then calls
/// PrescriptionReportBuilder.Build(...) and IReportExportService.Render(...) to get a PDF or Excel file (see the README below).
/// </summary>
public sealed record PrescriptionReportData(
    string PrescriptionNumber, DateTime IssuedAt,
    string PatientName, string? PatientUserName, int? PatientAge, string? PatientGender,
    string DoctorName, string? DoctorSpecialty,
    string? Diagnosis, string? Notes,
    IReadOnlyList<PrescriptionMedicineLine> Medicines,
    IReadOnlyList<string>? InteractionWarnings = null);

// How the prescription feature plugs in (3 lines in its controller):
//
//   var data = new PrescriptionReportData(rx.Number, rx.IssuedAt, patient.FullName, ..., lines, warnings);
//   var file = _reports.Render(PrescriptionReportBuilder.Build(data), ExportFormat.Pdf);   // or ExportFormat.Excel
//   return File(file.Content, file.ContentType, file.FileName);
public static class PrescriptionReportBuilder
{
    public static ReportDocument Build(PrescriptionReportData d)
    {
        var doc = new ReportDocument { Title = "Prescription", Subtitle = d.PrescriptionNumber, FileName = "prescription-" + d.PrescriptionNumber };

        doc.Details.Add(new ReportLine("Prescription no.", d.PrescriptionNumber));
        doc.Details.Add(new ReportLine("Date", d.IssuedAt.ToString("dd MMM yyyy")));
        doc.Details.Add(new ReportLine("Patient", d.PatientName));
        doc.Details.Add(new ReportLine("Patient ID", d.PatientUserName ?? "-"));
        doc.Details.Add(new ReportLine("Age / gender", $"{(d.PatientAge is { } a ? a + " yrs" : "-")} / {d.PatientGender ?? "-"}"));
        doc.Details.Add(new ReportLine("Doctor", d.DoctorName));
        doc.Details.Add(new ReportLine("Specialty", d.DoctorSpecialty ?? "-"));
        doc.Details.Add(new ReportLine("Diagnosis", string.IsNullOrWhiteSpace(d.Diagnosis) ? "-" : d.Diagnosis));

        var meds = new ReportTable()
            .AddColumn("No.", ColumnType.Number, 0.5).AddColumn("Medicine", weight: 2.5).AddColumn("Dosage", weight: 1.3)
            .AddColumn("Frequency", weight: 1.5).AddColumn("Days", ColumnType.Number, 0.7).AddColumn("Instructions", weight: 3);
        var n = 1;
        foreach (var m in d.Medicines) meds.AddRow(n++, m.Name, m.Dosage, m.Frequency, m.DurationDays, m.Instructions ?? "");
        doc.Sections.Add(new ReportSection { Heading = "Medicines", Table = meds });

        if (d.InteractionWarnings is { Count: > 0 })
        {
            var warnings = new ReportTable().AddColumn("Drug interaction warnings");
            foreach (var w in d.InteractionWarnings) warnings.AddRow(w);
            doc.Sections.Add(new ReportSection { Heading = "Warnings", Table = warnings });
        }

        doc.Footer = string.IsNullOrWhiteSpace(d.Notes)
            ? "Computer-generated prescription. Take medicines only as directed by your doctor."
            : "Doctor's note: " + d.Notes + "  |  Computer-generated prescription. Take medicines only as directed by your doctor.";
        return doc;
    }
}
