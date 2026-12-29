using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Reporting.Providers;

/// <summary>Lab orders by date and status. Admin: all; doctor: own orders; patient: own orders.</summary>
public sealed class LabOrdersReportProvider : IReportProvider
{
    private readonly ILabService _lab;
    public LabOrdersReportProvider(ILabService lab) => _lab = lab;

    public ReportDefinition Definition { get; } = new(
        "lab-orders", "Lab orders", "Lab test orders by date and status.", "bi-clipboard2-pulse",
        new[] { Roles.Admin, Roles.Doctor, Roles.Patient }, ReportInputs.DateRange | ReportInputs.Status,
        StatusOptions: Enum.GetNames<LabOrderStatus>(), Order: 60);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var filter = new LabOrderFilter { From = p.From, To = p.To, Take = ReportLimits.MaxRows };
        if (Enum.TryParse<LabOrderStatus>(p.Status, true, out var status)) filter.Status = status;

        var list = await _lab.ListOrdersAsync(filter, ctx.UserId, ctx.Role);
        var showPatient = ctx.Role != Roles.Patient;

        var t = new ReportTable().AddColumn("Order no.", weight: 1.5).AddColumn("Date", ColumnType.DateTime, 1.4);
        if (showPatient) t.AddColumn("Patient", weight: 2);
        t.AddColumn("Doctor", weight: 2).AddColumn("Tests", weight: 4).AddColumn("Priority").AddColumn("Status").AddColumn("Total", ColumnType.Money);
        foreach (var o in list)
        {
            var cells = new List<object?> { o.Number, o.OrderedAt };
            if (showPatient) cells.Add(o.PatientName);
            cells.AddRange(new object?[] { o.DoctorName ?? "-", o.TestNames, o.Priority.ToString(), o.Status.ToString(), o.Total });
            t.AddRow(cells.ToArray());
        }

        var doc = new ReportDocument { Title = ctx.Role == Roles.Patient ? "My lab orders" : "Lab orders report", FileName = "lab-orders", Landscape = true };
        doc.Details.Add(new ReportLine("Period", ReportFormat.Period(p.From, p.To)));
        doc.Details.Add(new ReportLine("Status", filter.Status?.ToString() ?? "All"));
        doc.Details.Add(new ReportLine("Orders", list.Count.ToString()));

        var section = new ReportSection { Heading = "Orders", Table = t };
        var active = list.Where(o => o.Status != LabOrderStatus.Cancelled).ToList();
        section.Lines.Add(new ReportLine("Orders (not cancelled)", active.Count.ToString()));
        section.Lines.Add(new ReportLine("Total value", active.Sum(o => o.Total).Money(), Emphasis: true));
        if (list.Count >= ReportLimits.MaxRows) section.Note = ReportLimits.CapNote;
        doc.Sections.Add(section);
        return doc;
    }
}

/// <summary>One finalized visit record. Doctor: own records and other doctors' finalized ones; patient: own finalized visits.</summary>
public sealed class VisitSummaryReportProvider : IReportProvider
{
    private readonly IEmrService _emr;
    public VisitSummaryReportProvider(IEmrService emr) => _emr = emr;

    public ReportDefinition Definition { get; } = new(
        "visit", "Visit summary", "A single visit record with vitals, diagnosis and plan.", "bi-journal-medical",
        new[] { Roles.Doctor, Roles.Patient }, ReportInputs.None, ListedOnHub: false);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        if (p.Id is null) throw new ReportException(ReportError.Invalid, "Choose a visit to export.");
        var v = await _emr.GetDetailsAsync(p.Id.Value, ctx.UserId, ctx.Role)
                ?? throw new ReportException(ReportError.NotFound, "Visit record not found.");
        if (v.Status != VisitStatus.Finalized) throw new ReportException(ReportError.Invalid, "Finalize the record before exporting it.");

        var doc = new ReportDocument { Title = "Visit summary", Subtitle = v.VisitDate.Pretty(), FileName = "visit-" + v.VisitDate.Iso() + "-" + v.Id };
        doc.Details.Add(new ReportLine("Patient", v.Patient.Name));
        if (!string.IsNullOrEmpty(v.Patient.Code)) doc.Details.Add(new ReportLine("Patient code", v.Patient.Code));
        if (v.Patient.Age is { } age) doc.Details.Add(new ReportLine("Age", age.ToString()));
        if (!string.IsNullOrEmpty(v.Patient.Gender)) doc.Details.Add(new ReportLine("Gender", v.Patient.Gender));
        if (!string.IsNullOrEmpty(v.Patient.BloodGroup)) doc.Details.Add(new ReportLine("Blood group", v.Patient.BloodGroup));
        if (!string.IsNullOrWhiteSpace(v.Patient.Allergies)) doc.Details.Add(new ReportLine("Allergies", v.Patient.Allergies));
        doc.Details.Add(new ReportLine("Doctor", v.DoctorName + (string.IsNullOrEmpty(v.Specialty) ? "" : " - " + v.Specialty)));
        doc.Details.Add(new ReportLine("Visit date", v.VisitDate.Pretty()));

        var vitals = new ReportSection { Heading = "Vitals" };
        if (v.SystolicBp is { } s && v.DiastolicBp is { } d) vitals.Lines.Add(new ReportLine("Blood pressure", $"{s}/{d} mmHg"));
        if (v.HeartRate is { } hr) vitals.Lines.Add(new ReportLine("Heart rate", hr + " bpm"));
        if (v.TemperatureC is { } tc) vitals.Lines.Add(new ReportLine("Temperature", tc.ToString("0.0") + " C"));
        if (v.OxygenSaturation is { } o2) vitals.Lines.Add(new ReportLine("SpO2", o2 + " %"));
        if (v.WeightKg is { } w) vitals.Lines.Add(new ReportLine("Weight", w.ToString("0.#") + " kg"));
        if (v.HeightCm is { } h) vitals.Lines.Add(new ReportLine("Height", h.ToString("0.#") + " cm"));
        if (v.Bmi is { } bmi) vitals.Lines.Add(new ReportLine("BMI", bmi.ToString("0.0")));
        if (vitals.Lines.Count > 0) doc.Sections.Add(vitals);

        var notes = new ReportSection { Heading = "Consultation" };
        void Add(string label, string? value) { if (!string.IsNullOrWhiteSpace(value)) notes.Lines.Add(new ReportLine(label, value)); }
        Add("Chief complaint", v.ChiefComplaint); Add("History", v.HistoryOfIllness); Add("Examination", v.Examination);
        Add("Diagnosis", v.Diagnosis); Add("Treatment plan", v.TreatmentPlan); Add("Advice", v.Advice);
        if (v.FollowUpDate is { } fu) notes.Lines.Add(new ReportLine("Follow-up", fu.Pretty()));
        doc.Sections.Add(notes);

        if (v.LabOrders.Count > 0)
        {
            var t = new ReportTable().AddColumn("Order no.").AddColumn("Tests", weight: 4).AddColumn("Status");
            foreach (var l in v.LabOrders) t.AddRow(l.Number, l.TestNames, l.Status.ToString());
            doc.Sections.Add(new ReportSection { Heading = "Lab orders", Table = t });
        }
        return doc;
    }
}

/// <summary>All visits of one patient. Doctor: pass the patient id in Q; patient: always their own.</summary>
public sealed class VisitHistoryReportProvider : IReportProvider
{
    private readonly IEmrService _emr;
    public VisitHistoryReportProvider(IEmrService emr) => _emr = emr;

    public ReportDefinition Definition { get; } = new(
        "visit-history", "Medical history", "A patient's visit history.", "bi-clock-history",
        new[] { Roles.Doctor, Roles.Patient }, ReportInputs.None, ListedOnHub: false);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var history = await _emr.GetHistoryAsync(p.Q, new VisitHistoryFilter(), ctx.UserId, ctx.Role)
                      ?? throw new ReportException(ReportError.NotFound, "Patient not found.");

        var doc = new ReportDocument
        {
            Title = ctx.Role == Roles.Patient ? "My medical history" : "Patient visit history",
            FileName = "visit-history-" + (history.Patient.Code ?? "patient").ToLowerInvariant(), Landscape = true
        };
        doc.Details.Add(new ReportLine("Patient", history.Patient.Name));
        if (!string.IsNullOrEmpty(history.Patient.Code)) doc.Details.Add(new ReportLine("Patient code", history.Patient.Code));
        if (!string.IsNullOrEmpty(history.Patient.BloodGroup)) doc.Details.Add(new ReportLine("Blood group", history.Patient.BloodGroup));
        if (!string.IsNullOrWhiteSpace(history.Patient.Allergies)) doc.Details.Add(new ReportLine("Allergies", history.Patient.Allergies));
        if (!string.IsNullOrWhiteSpace(history.Patient.ChronicConditions)) doc.Details.Add(new ReportLine("Chronic conditions", history.Patient.ChronicConditions));
        doc.Details.Add(new ReportLine("Visits", history.Visits.Count.ToString()));

        var t = new ReportTable().AddColumn("Date", ColumnType.Date).AddColumn("Doctor", weight: 2).AddColumn("Specialty", weight: 1.5)
            .AddColumn("Chief complaint", weight: 3).AddColumn("Diagnosis", weight: 3).AddColumn("Status");
        foreach (var v in history.Visits)
            t.AddRow(v.Date, v.DoctorName, v.Specialty ?? "", v.ChiefComplaint ?? "", v.Diagnosis ?? "", v.Status.ToString());
        doc.Sections.Add(new ReportSection { Heading = "Visits", Table = t });
        return doc;
    }
}

/// <summary>Payment receipt for an online payment. Admin: any; patient: own.</summary>
public sealed class ReceiptReportProvider : IReportProvider
{
    private readonly IPaymentService _payments;
    public ReceiptReportProvider(IPaymentService payments) => _payments = payments;

    public ReportDefinition Definition { get; } = new(
        "receipt", "Payment receipt", "Receipt for an online payment.", "bi-receipt-cutoff",
        new[] { Roles.Admin, Roles.Patient }, ReportInputs.None, ListedOnHub: false);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        if (p.Id is null) throw new ReportException(ReportError.Invalid, "Choose a receipt to export.");
        var r = await _payments.GetReceiptAsync(p.Id.Value, ctx.UserId, ctx.Role)
                ?? throw new ReportException(ReportError.NotFound, "Receipt not found.");

        var doc = new ReportDocument { Title = "Payment receipt", Subtitle = r.ReceiptNumber, FileName = "receipt-" + r.ReceiptNumber };
        doc.Details.Add(new ReportLine("Receipt no.", r.ReceiptNumber));
        doc.Details.Add(new ReportLine("Paid on", r.PaidAt.ToString("dd MMM yyyy, HH:mm")));
        doc.Details.Add(new ReportLine("Received from", r.PatientName));
        doc.Details.Add(new ReportLine("Invoice", r.InvoiceNumber));
        if (!string.IsNullOrEmpty(r.CardText)) doc.Details.Add(new ReportLine("Paid with", r.CardText));

        var section = new ReportSection { Heading = "Payment" };
        section.Lines.Add(new ReportLine("Invoice subtotal", r.Subtotal.Money()));
        if (r.DiscountAmount > 0) section.Lines.Add(new ReportLine("Discount", "- " + r.DiscountAmount.Money()));
        if (r.InsuranceAmount > 0) section.Lines.Add(new ReportLine("Insurance coverage", "- " + r.InsuranceAmount.Money()));
        section.Lines.Add(new ReportLine("Amount paid", r.Amount.Money(), Emphasis: true));
        if (r.Currency != "BDT") section.Lines.Add(new ReportLine("Charged by Stripe (test mode)", $"{r.ChargedAmount:N2} {r.Currency}"));
        doc.Sections.Add(section);
        if (!string.IsNullOrEmpty(r.Reference)) doc.Footer = "Payment reference: " + r.Reference;
        return doc;
    }
}
