using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Reporting.Providers;

/// <summary>One prescription (Id). Doctor: own; patient: own, once issued.</summary>
public sealed class PrescriptionReportProvider : IReportProvider
{
    private readonly IPrescriptionService _rx;
    public PrescriptionReportProvider(IPrescriptionService rx) => _rx = rx;

    public ReportDefinition Definition { get; } = new(
        "prescription", "Prescription", "A single e-prescription.", "bi-prescription2",
        new[] { Roles.Doctor, Roles.Patient }, ReportInputs.None, ListedOnHub: false);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        if (p.Id is null) throw new ReportException(ReportError.Invalid, "Choose a prescription to export.");
        var rx = await _rx.GetDetailsAsync(p.Id.Value, ctx.UserId, ctx.Role)
                 ?? throw new ReportException(ReportError.NotFound, "Prescription not found.");
        if (rx.Status == PrescriptionStatus.Draft) throw new ReportException(ReportError.Invalid, "Issue the prescription before exporting it.");

        var doc = new ReportDocument { Title = "Prescription", Subtitle = rx.Number, FileName = "prescription-" + rx.Number.ToLowerInvariant() };
        doc.Details.Add(new ReportLine("Patient", rx.Patient.Name));
        if (!string.IsNullOrEmpty(rx.Patient.Code)) doc.Details.Add(new ReportLine("Patient code", rx.Patient.Code));
        if (rx.Patient.Age is { } age) doc.Details.Add(new ReportLine("Age", age.ToString()));
        if (!string.IsNullOrEmpty(rx.Patient.Gender)) doc.Details.Add(new ReportLine("Gender", rx.Patient.Gender));
        if (!string.IsNullOrWhiteSpace(rx.Patient.Allergies)) doc.Details.Add(new ReportLine("Allergies", rx.Patient.Allergies));
        doc.Details.Add(new ReportLine("Doctor", rx.DoctorName + (string.IsNullOrEmpty(rx.Specialty) ? "" : " - " + rx.Specialty)));
        if (rx.IssuedDate is { } d) doc.Details.Add(new ReportLine("Issued", d.Pretty()));
        if (rx.Status == PrescriptionStatus.Cancelled) doc.Details.Add(new ReportLine("Status", "CANCELLED", Emphasis: true));
        if (!string.IsNullOrWhiteSpace(rx.Diagnosis)) doc.Details.Add(new ReportLine("Diagnosis", rx.Diagnosis));

        var t = new ReportTable().AddColumn("Medicine", weight: 3).AddColumn("Dose", weight: 1.5).AddColumn("How often", weight: 2)
            .AddColumn("Days", ColumnType.Number).AddColumn("Instructions", weight: 3);
        foreach (var i in rx.Items)
            t.AddRow(i.DrugName + (string.IsNullOrEmpty(i.Strength) ? "" : " " + i.Strength), i.Dose, i.Frequency, i.DurationDays, i.Instructions ?? "");
        var meds = new ReportSection { Heading = "Medicines", Table = t };
        if (!string.IsNullOrWhiteSpace(rx.Notes)) meds.Lines.Add(new ReportLine("Advice", rx.Notes));
        doc.Sections.Add(meds);
        doc.Footer = "This prescription was issued electronically by Smart Clinic.";
        return doc;
    }
}

/// <summary>Released lab results of one order (Id). Patients only get released results.</summary>
public sealed class LabResultReportProvider : IReportProvider
{
    private readonly ILabService _lab;
    private readonly ILabResultService _results;
    public LabResultReportProvider(ILabService lab, ILabResultService results) { _lab = lab; _results = results; }

    public ReportDefinition Definition { get; } = new(
        "lab-result", "Lab result", "Test values and the doctor's comment for one lab order.", "bi-clipboard2-data",
        new[] { Roles.Admin, Roles.Doctor, Roles.Patient }, ReportInputs.None, ListedOnHub: false);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        if (p.Id is null) throw new ReportException(ReportError.Invalid, "Choose a lab order to export.");
        var order = await _lab.GetOrderAsync(p.Id.Value, ctx.UserId, ctx.Role) ?? throw new ReportException(ReportError.NotFound, "Lab order not found.");
        var res = await _results.GetViewAsync(p.Id.Value, ctx.UserId, ctx.Role);
        if (res is null || !res.Visible || !res.HasValues) throw new ReportException(ReportError.Invalid, "There are no results to export yet.");

        var doc = new ReportDocument { Title = "Lab result", Subtitle = order.Number, FileName = "lab-result-" + order.Number.ToLowerInvariant() };
        doc.Details.Add(new ReportLine("Patient", order.PatientName));
        doc.Details.Add(new ReportLine("Ordered by", order.DoctorName ?? "Front desk"));
        doc.Details.Add(new ReportLine("Ordered", order.OrderedAt.ToString("dd MMM yyyy, HH:mm")));
        if (res.ReleasedAt is { } rel) doc.Details.Add(new ReportLine("Released", rel.ToString("dd MMM yyyy, HH:mm")));
        else doc.Details.Add(new ReportLine("Status", "Waiting for doctor review (not released)", Emphasis: true));

        var t = new ReportTable().AddColumn("Test", weight: 3).AddColumn("Result", weight: 1.5).AddColumn("Unit").AddColumn("Reference", weight: 1.5).AddColumn("Flag").AddColumn("Remarks", weight: 2);
        foreach (var l in res.Lines)
            t.AddRow(l.TestName ?? "", l.ResultValue ?? "", l.ResultUnit ?? "", l.ReferenceRange ?? "", l.ResultFlag == LabResultFlag.None ? "" : l.ResultFlag.ToString(), l.ResultRemarks ?? "");
        var section = new ReportSection { Heading = "Results", Table = t };
        if (!string.IsNullOrWhiteSpace(res.DoctorComment)) section.Lines.Add(new ReportLine("Doctor's comment", res.DoctorComment));
        doc.Sections.Add(section);
        return doc;
    }
}

/// <summary>Patient feedback. Admin: all; doctor: own reviews (hidden ones left out).</summary>
public sealed class FeedbackReportProvider : IReportProvider
{
    private readonly IFeedbackService _feedback;
    public FeedbackReportProvider(IFeedbackService feedback) => _feedback = feedback;

    public ReportDefinition Definition { get; } = new(
        "feedback", "Patient feedback", "Ratings and comments from patients.", "bi-star",
        new[] { Roles.Admin, Roles.Doctor }, ReportInputs.DateRange | ReportInputs.Doctor, Order: 70);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var filter = new FeedbackFilter { From = p.From, To = p.To, DoctorId = ctx.Role == Roles.Admin ? p.DoctorId : null, Take = ReportLimits.MaxRows, Visibility = "all" };
        var vm = await _feedback.GetIndexAsync(filter, ctx.UserId, ctx.Role);

        var t = new ReportTable().AddColumn("Date", ColumnType.Date);
        if (ctx.Role == Roles.Admin) t.AddColumn("Doctor", weight: 2);
        t.AddColumn("Patient", weight: 2).AddColumn("Rating", ColumnType.Number).AddColumn("Comment", weight: 5).AddColumn("Doctor reply", weight: 3);
        if (ctx.Role == Roles.Admin) t.AddColumn("Shown");
        foreach (var f in vm.Items)
        {
            var cells = new List<object?> { f.VisitDate };
            if (ctx.Role == Roles.Admin) cells.Add(f.DoctorName);
            cells.AddRange(new object?[] { f.PatientName, f.Rating, f.Comment ?? "", f.DoctorReply ?? "" });
            if (ctx.Role == Roles.Admin) cells.Add(f.IsHidden ? "Hidden" : "Yes");
            t.AddRow(cells.ToArray());
        }

        var doc = new ReportDocument { Title = "Patient feedback", FileName = "feedback", Landscape = true };
        doc.Details.Add(new ReportLine("Period", ReportFormat.Period(p.From, p.To)));
        doc.Details.Add(new ReportLine("Reviews", vm.Items.Count.ToString()));
        var section = new ReportSection { Heading = "Reviews", Table = t };
        section.Lines.Add(new ReportLine("Average rating (shown reviews)", vm.Count == 0 ? "-" : vm.Average.ToString("0.0") + " / 5", Emphasis: true));
        if (vm.Items.Count >= ReportLimits.MaxRows) section.Note = ReportLimits.CapNote;
        doc.Sections.Add(section);
        return doc;
    }
}

/// <summary>Cancellations, reschedules and no-shows. Admin: all; doctor: own. The "Status" input filters by the kind of change.</summary>
public sealed class AppointmentChangesReportProvider : IReportProvider
{
    private readonly IAppointmentChangeService _changes;
    public AppointmentChangesReportProvider(IAppointmentChangeService changes) => _changes = changes;

    public ReportDefinition Definition { get; } = new(
        "appointment-changes", "Cancellations and changes", "Cancelled, rescheduled and no-show appointments with the policy outcome.", "bi-calendar-x",
        new[] { Roles.Admin, Roles.Doctor }, ReportInputs.DateRange | ReportInputs.Status,
        StatusOptions: Enum.GetNames<AppointmentChangeKind>(), Order: 75);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var filter = new AppointmentChangeFilter { From = p.From, To = p.To, Take = ReportLimits.MaxRows };
        if (Enum.TryParse<AppointmentChangeKind>(p.Status, true, out var kind)) filter.Kind = kind;
        var vm = await _changes.GetHistoryAsync(filter, ctx.UserId, ctx.Role);

        var t = new ReportTable().AddColumn("Changed", ColumnType.DateTime, 1.4).AddColumn("Change").AddColumn("By").AddColumn("Patient", weight: 2).AddColumn("Doctor", weight: 2)
            .AddColumn("Was", weight: 1.6).AddColumn("Now", weight: 1.6).AddColumn("Late").AddColumn("Refund").AddColumn("Reason", weight: 3);
        foreach (var c in vm.Items)
            t.AddRow(c.At, c.Kind.ToString(), c.ChangedByRole, c.PatientName, c.DoctorName,
                $"{c.FromDate.Pretty()} {c.FromStart.Hm()}", c.ToDate is { } d && c.ToStart is { } s ? $"{d.Pretty()} {s.Hm()}" : "",
                c.IsLate && c.Kind != AppointmentChangeKind.NoShow ? "Late" : "", !c.RefundDue ? "" : c.RefundHandledAt is null ? "Due" : "Done", c.Reason ?? "");

        var doc = new ReportDocument { Title = "Cancellations and changes", FileName = "appointment-changes", Landscape = true };
        doc.Details.Add(new ReportLine("Period", ReportFormat.Period(p.From, p.To)));
        doc.Details.Add(new ReportLine("Change", filter.Kind?.ToString() ?? "All"));
        var section = new ReportSection { Heading = "Changes", Table = t };
        section.Lines.Add(new ReportLine("Cancelled", vm.Items.Count(i => i.Kind == AppointmentChangeKind.Cancelled).ToString()));
        section.Lines.Add(new ReportLine("Rescheduled", vm.Items.Count(i => i.Kind == AppointmentChangeKind.Rescheduled).ToString()));
        section.Lines.Add(new ReportLine("No-shows", vm.Items.Count(i => i.Kind == AppointmentChangeKind.NoShow).ToString()));
        section.Lines.Add(new ReportLine("Refunds still due", vm.Items.Count(i => i.RefundDue && i.RefundHandledAt is null).ToString(), Emphasis: true));
        if (vm.Items.Count >= ReportLimits.MaxRows) section.Note = ReportLimits.CapNote;
        doc.Sections.Add(section);
        return doc;
    }
}

/// <summary>The analytics page as a document: key numbers and the main tables for a period.</summary>
public sealed class AnalyticsSummaryReportProvider : IReportProvider
{
    private readonly IAnalyticsService _analytics;
    public AnalyticsSummaryReportProvider(IAnalyticsService analytics) => _analytics = analytics;

    public ReportDefinition Definition { get; } = new(
        "analytics-summary", "Analytics summary", "Key numbers, busiest times and top lists for a period.", "bi-graph-up",
        new[] { Roles.Admin, Roles.Doctor }, ReportInputs.DateRange, Order: 80);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var to = p.To ?? ClinicTime.Today;
        var from = p.From ?? to.AddDays(-29);
        var a = await _analytics.BuildAsync(from, to, ctx.UserId, ctx.Role);

        var doc = new ReportDocument { Title = "Analytics summary", Subtitle = ctx.Role == Roles.Doctor ? "Own patients and visits" : "Whole clinic", FileName = "analytics-summary", Landscape = true };
        doc.Details.Add(new ReportLine("Period", ReportFormat.Period(a.From, a.To)));

        var kpi = new ReportSection { Heading = "Key numbers" };
        foreach (var k in a.Kpis) kpi.Lines.Add(new ReportLine(k.Label, k.Value + (k.Hint is null ? "" : " (" + k.Hint + ")")));
        doc.Sections.Add(kpi);

        void Series(string id, string heading, string firstColumn)
        {
            var c = a.Charts.FirstOrDefault(x => x.Id == id);
            if (c is null || c.IsEmpty) return;
            var t = new ReportTable().AddColumn(firstColumn, weight: 2);
            foreach (var s in c.Series) t.AddColumn(s.Name, c.Money ? ColumnType.Money : ColumnType.Number);
            for (var i = 0; i < c.Labels.Length; i++)
            {
                var cells = new List<object?> { c.Labels[i] };
                cells.AddRange(c.Series.Select(s => (object?)s.Values[i]));
                t.AddRow(cells.ToArray());
            }
            doc.Sections.Add(new ReportSection { Heading = heading, Table = t });
        }
        Series("byDay", "Appointments over time", "Period");
        Series("revenue", "Revenue", "Period");
        Series("hours", "Busiest hours", "Hour");
        Series("weekday", "By weekday", "Day");

        if (a.Doctors.Count > 0)
        {
            var t = new ReportTable().AddColumn("Doctor", weight: 3).AddColumn("Appointments", ColumnType.Number).AddColumn("Completed", ColumnType.Number)
                .AddColumn("Rating").AddColumn("Revenue", ColumnType.Money);
            foreach (var d in a.Doctors) t.AddRow(d.Name, d.Appointments, d.Completed, d.Rating is { } r ? $"{r:0.0} ({d.RatingCount})" : "-", d.Revenue);
            doc.Sections.Add(new ReportSection { Heading = "Doctors", Table = t });
        }
        void Top(string heading, List<AnCountRow> rows)
        {
            if (rows.Count == 0) return;
            var t = new ReportTable().AddColumn(heading.Replace("Top ", ""), weight: 4).AddColumn("Count", ColumnType.Number);
            foreach (var r in rows) t.AddRow(r.Name, r.Count);
            doc.Sections.Add(new ReportSection { Heading = heading, Table = t });
        }
        Top("Top diagnoses", a.Diagnoses);
        Top("Top lab tests", a.LabTests);
        return doc;
    }
}
