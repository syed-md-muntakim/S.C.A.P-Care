using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Reporting.Providers;

/// <summary>One bill / invoice: items, discount, insurance and what the patient pays. Admin: any; patient: only their own.</summary>
public sealed class InvoiceReportProvider : IReportProvider
{
    private readonly IBillingService _billing;
    public InvoiceReportProvider(IBillingService billing) => _billing = billing;

    public ReportDefinition Definition { get; } = new(
        "invoice", "Bill / Invoice", "A single bill with items, discount and insurance.", "bi-receipt",
        new[] { Roles.Admin, Roles.Patient }, ReportInputs.None, ListedOnHub: false);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        if (p.Id is null) throw new ReportException(ReportError.Invalid, "Choose an invoice to export.");
        var inv = await _billing.GetDetailsAsync(p.Id.Value, ctx.UserId, ctx.Role == Roles.Admin)
                  ?? throw new ReportException(ReportError.NotFound, "Invoice not found.");

        var doc = new ReportDocument { Title = "Invoice", Subtitle = inv.Number, FileName = "invoice-" + inv.Number };
        doc.Details.Add(new ReportLine("Invoice no.", inv.Number));
        doc.Details.Add(new ReportLine("Status", inv.Status + (inv.IsOverdue ? " (overdue)" : "")));
        doc.Details.Add(new ReportLine("Issued", inv.IssueDate.Pretty()));
        doc.Details.Add(new ReportLine("Due", inv.DueDate.Pretty()));
        doc.Details.Add(new ReportLine("Patient", inv.PatientName));
        doc.Details.Add(new ReportLine("Patient ID", inv.PatientUserName ?? "-"));
        if (!string.IsNullOrEmpty(inv.PatientPhone)) doc.Details.Add(new ReportLine("Phone", inv.PatientPhone));
        if (inv.DoctorName is not null) doc.Details.Add(new ReportLine("Doctor", inv.DoctorName));
        if (inv.VisitSummary is not null) doc.Details.Add(new ReportLine("Visit", inv.VisitSummary));
        if (inv.PaidAt is not null) doc.Details.Add(new ReportLine("Paid on", inv.PaidAt));
        if (inv.PaymentMethod is not null) doc.Details.Add(new ReportLine("Payment method", inv.PaymentMethod + (string.IsNullOrEmpty(inv.PaymentReference) ? "" : " (" + inv.PaymentReference + ")")));

        var items = new ReportTable()
            .AddColumn("Category", weight: 1.2).AddColumn("Description", weight: 4)
            .AddColumn("Qty", ColumnType.Number, 0.7).AddColumn("Unit price", ColumnType.Money, 1.4).AddColumn("Total", ColumnType.Money, 1.4);
        foreach (var l in inv.Items) items.AddRow(l.Category.ToString(), l.Description, l.Quantity, l.UnitPrice, l.LineTotal);

        var section = new ReportSection { Heading = "Items", Table = items };
        section.Lines.Add(new ReportLine("Subtotal", inv.Subtotal.Money()));
        if (inv.DiscountAmount > 0)
            section.Lines.Add(new ReportLine("Discount" + (inv.DiscountType == DiscountType.Percent ? $" ({inv.DiscountValue:0.##}%)" : ""), "- " + inv.DiscountAmount.Money()));
        if (inv.InsuranceAmount > 0)
            section.Lines.Add(new ReportLine($"Insurance ({inv.InsuranceProvider}, {inv.InsuranceCoveragePercent:0.##}%)", "- " + inv.InsuranceAmount.Money()));
        section.Lines.Add(new ReportLine("Patient pays", inv.TotalPayable.Money(), Emphasis: true));
        doc.Sections.Add(section);

        var notes = new List<string>();
        if (!string.IsNullOrEmpty(inv.DiscountReason)) notes.Add("Discount reason: " + inv.DiscountReason);
        if (inv.InsuranceAmount > 0) notes.Add($"Insurance policy {inv.InsurancePolicyNumber}; claim {inv.InsuranceStatus}.");
        if (!string.IsNullOrEmpty(inv.Notes)) notes.Add("Note: " + inv.Notes);
        doc.Footer = notes.Count == 0 ? null : string.Join("  ", notes);
        return doc;
    }
}

/// <summary>Invoice register (admin: everyone) or personal statement (patient: own invoices only).</summary>
public sealed class InvoiceRegisterReportProvider : IReportProvider
{
    private readonly IBillingService _billing;
    public InvoiceRegisterReportProvider(IBillingService billing) => _billing = billing;

    public ReportDefinition Definition { get; } = new(
        "invoices", "Invoices & billing register", "Invoices with discounts, insurance and payment status, with totals.", "bi-receipt",
        new[] { Roles.Admin, Roles.Patient }, ReportInputs.DateRange | ReportInputs.Status,
        StatusOptions: new[] { "Unpaid", "Paid", "Cancelled" }, Order: 10);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var isPatient = ctx.Role == Roles.Patient;
        var filter = new InvoiceFilter
        {
            From = p.From, To = p.To, Q = p.Q, Take = ReportLimits.MaxRows,
            PatientId = isPatient ? ctx.UserId : null      // a patient can only ever export their own invoices
        };
        if (Enum.TryParse<InvoiceStatus>(p.Status, true, out var status)) filter.Status = status;

        var list = await _billing.ListAsync(filter);
        var doc = new ReportDocument
        {
            Title = isPatient ? "My invoice statement" : "Invoice register",
            FileName = isPatient ? "my-invoices" : "invoice-register",
            Landscape = true
        };
        doc.Details.Add(new ReportLine("Period", ReportFormat.Period(p.From, p.To)));
        doc.Details.Add(new ReportLine("Status", filter.Status?.ToString() ?? "All"));
        doc.Details.Add(new ReportLine("Invoices", list.Count.ToString()));

        var t = new ReportTable().AddColumn("Invoice", weight: 1.5);
        if (!isPatient) t.AddColumn("Patient", weight: 2);
        t.AddColumn("Issued", ColumnType.Date).AddColumn("Due", ColumnType.Date)
         .AddColumn("Subtotal", ColumnType.Money).AddColumn("Discount", ColumnType.Money)
         .AddColumn("Insurance", ColumnType.Money).AddColumn("Patient pays", ColumnType.Money)
         .AddColumn("Status", weight: 1.1).AddColumn("Claim", weight: 1.1);

        foreach (var i in list)
        {
            var cells = new List<object?> { i.Number };
            if (!isPatient) cells.Add(i.PatientName);
            cells.AddRange(new object?[] { i.IssueDate, i.DueDate, i.Subtotal, i.DiscountAmount, i.InsuranceAmount, i.TotalPayable,
                                           i.Status + (i.IsOverdue ? " (overdue)" : ""), i.InsuranceStatus == InsuranceClaimStatus.None ? "-" : i.InsuranceStatus.ToString() });
            t.AddRow(cells.ToArray());
        }

        var live = list.Where(i => i.Status != InvoiceStatus.Cancelled).ToList();
        var totals = new List<object?> { "Total (excluding cancelled)" };
        if (!isPatient) totals.Add(null);
        totals.AddRange(new object?[] { null, null, live.Sum(i => i.Subtotal), live.Sum(i => i.DiscountAmount), live.Sum(i => i.InsuranceAmount), live.Sum(i => i.TotalPayable), null, null });
        t.TotalsRow = totals.ToArray();

        var section = new ReportSection { Heading = "Invoices", Table = t };
        section.Lines.Add(new ReportLine("Collected (paid)", live.Where(i => i.Status == InvoiceStatus.Paid).Sum(i => i.TotalPayable).Money()));
        section.Lines.Add(new ReportLine("Outstanding (unpaid)", live.Where(i => i.Status == InvoiceStatus.Unpaid).Sum(i => i.TotalPayable).Money(), Emphasis: true));
        section.Lines.Add(new ReportLine("Insurance claims pending", live.Where(i => i.InsuranceStatus == InsuranceClaimStatus.Pending).Sum(i => i.InsuranceAmount).Money()));
        if (list.Count >= ReportLimits.MaxRows) section.Note = ReportLimits.CapNote;
        doc.Sections.Add(section);
        return doc;
    }
}
