using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Reporting.Providers;

/// <summary>Appointments by date, doctor and status. Admin: all; doctor: own patients; patient: own visits.</summary>
public sealed class AppointmentsReportProvider : IReportProvider
{
    private readonly IAppointmentRepository _appts;
    public AppointmentsReportProvider(IAppointmentRepository appts) => _appts = appts;

    public ReportDefinition Definition { get; } = new(
        "appointments", "Appointments", "Appointments by date, doctor and status.", "bi-calendar-check",
        new[] { Roles.Admin, Roles.Doctor, Roles.Patient }, ReportInputs.DateRange | ReportInputs.Status | ReportInputs.Doctor,
        StatusOptions: Enum.GetNames<AppointmentStatus>(), Order: 20);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var filter = new AppointmentFilter { From = p.From, To = p.To, Take = ReportLimits.MaxRows };
        if (ctx.Role == Roles.Patient) filter.PatientId = ctx.UserId;
        else if (ctx.Role == Roles.Doctor) filter.DoctorId = ctx.UserId;
        else if (!string.IsNullOrEmpty(p.DoctorId)) filter.DoctorId = p.DoctorId;
        if (Enum.TryParse<AppointmentStatus>(p.Status, true, out var status)) filter.Status = status;

        var list = await _appts.QueryAsync(filter);
        var showPatient = ctx.Role != Roles.Patient;
        var showDoctor = ctx.Role != Roles.Doctor;

        var doc = new ReportDocument
        {
            Title = ctx.Role == Roles.Patient ? "My appointments" : "Appointments report",
            FileName = "appointments", Landscape = true
        };
        doc.Details.Add(new ReportLine("Period", ReportFormat.Period(p.From, p.To)));
        doc.Details.Add(new ReportLine("Status", filter.Status?.ToString() ?? "All"));
        doc.Details.Add(new ReportLine("Appointments", list.Count.ToString()));

        var t = new ReportTable().AddColumn("Date", ColumnType.Date).AddColumn("Time");
        if (showPatient) t.AddColumn("Patient", weight: 2);
        if (showDoctor) t.AddColumn("Doctor", weight: 2);
        t.AddColumn("Specialty", weight: 1.5).AddColumn("Status").AddColumn("Token", weight: 0.7).AddColumn("Reason", weight: 3);

        foreach (var a in list)
        {
            var cells = new List<object?> { a.AppointmentDate, $"{a.StartTime.Hm()} - {a.EndTime.Hm()}" };
            if (showPatient) cells.Add(a.Patient?.FullName ?? "Patient");
            if (showDoctor) cells.Add(NameFormat.Doctor(a.Doctor?.FullName ?? "Doctor"));
            cells.AddRange(new object?[] { a.Doctor?.Specialty ?? "-", a.Status.ToString(), a.Token is null ? "-" : "#" + a.Token.TokenNumber, a.Reason ?? "" });
            t.AddRow(cells.ToArray());
        }

        var section = new ReportSection { Heading = "Appointments", Table = t };
        section.Lines.Add(new ReportLine("Total appointments", list.Count.ToString(), Emphasis: true));
        foreach (var g in list.GroupBy(a => a.Status).OrderBy(g => g.Key))
            section.Lines.Add(new ReportLine(g.Key.ToString(), g.Count().ToString()));
        if (list.Count >= ReportLimits.MaxRows) section.Note = ReportLimits.CapNote;
        doc.Sections.Add(section);
        return doc;
    }
}

/// <summary>Daily queue / token log with waiting times. Admin: all doctors; doctor: own queue.</summary>
public sealed class QueueReportProvider : IReportProvider
{
    private readonly IQueueRepository _tokens;
    private readonly UserManager<ApplicationUser> _users;
    public QueueReportProvider(IQueueRepository tokens, UserManager<ApplicationUser> users) { _tokens = tokens; _users = users; }

    public ReportDefinition Definition { get; } = new(
        "queue", "Queue & token log", "Tokens issued on a day, with call times and waiting time.", "bi-ticket-perforated",
        new[] { Roles.Admin, Roles.Doctor }, ReportInputs.SingleDate | ReportInputs.Doctor, Order: 30);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var date = p.Date ?? ClinicTime.Today;

        List<ApplicationUser> doctors;
        if (ctx.Role == Roles.Doctor)
        {
            var me = await _users.FindByIdAsync(ctx.UserId);
            doctors = me is null ? new() : new() { me };
        }
        else
        {
            doctors = (await _users.GetUsersInRoleAsync(Roles.Doctor)).Where(d => d.IsApproved && d.IsActive)
                .Where(d => string.IsNullOrEmpty(p.DoctorId) || d.Id == p.DoctorId).OrderBy(d => d.FullName).ToList();
        }

        var t = new ReportTable().AddColumn("Doctor", weight: 2).AddColumn("Token", ColumnType.Number, 0.7).AddColumn("Patient", weight: 2)
            .AddColumn("Slot").AddColumn("Status").AddColumn("Issued", ColumnType.Time).AddColumn("Called", ColumnType.Time)
            .AddColumn("Completed", ColumnType.Time).AddColumn("Waited (min)", ColumnType.Number);

        var all = new List<QueueToken>();
        foreach (var d in doctors)
        {
            foreach (var k in await _tokens.ForDoctorAsync(d.Id, date))
            {
                all.Add(k);
                int? waited = k.CalledAt is { } called ? (int)Math.Round((called - k.IssuedAt).TotalMinutes) : null;
                t.AddRow(NameFormat.Doctor(d.FullName), k.TokenNumber, k.Patient?.FullName ?? "Patient",
                    k.Appointment is null ? "-" : k.Appointment.StartTime.Hm(), k.Status.ToString(),
                    TimeOnly.FromDateTime(k.IssuedAt), k.CalledAt is { } c1 ? TimeOnly.FromDateTime(c1) : null,
                    k.CompletedAt is { } c2 ? TimeOnly.FromDateTime(c2) : null, waited);
            }
        }

        var doc = new ReportDocument { Title = "Queue & token log", FileName = "queue-" + date.Iso(), Landscape = true };
        doc.Details.Add(new ReportLine("Date", date.Pretty()));
        doc.Details.Add(new ReportLine("Doctors", doctors.Count.ToString()));

        var section = new ReportSection { Heading = "Tokens", Table = t };
        section.Lines.Add(new ReportLine("Tokens issued", all.Count.ToString(), Emphasis: true));
        section.Lines.Add(new ReportLine("Completed", all.Count(x => x.Status == TokenStatus.Completed).ToString()));
        section.Lines.Add(new ReportLine("Skipped", all.Count(x => x.Status == TokenStatus.Skipped).ToString()));
        section.Lines.Add(new ReportLine("Still waiting", all.Count(x => x.Status == TokenStatus.Waiting).ToString()));
        var waits = all.Where(x => x.CalledAt != null).Select(x => (x.CalledAt!.Value - x.IssuedAt).TotalMinutes).ToList();
        section.Lines.Add(new ReportLine("Average wait", waits.Count == 0 ? "-" : Math.Round(waits.Average()) + " min"));
        doc.Sections.Add(section);
        return doc;
    }
}

/// <summary>Medicine stock list with value and alerts (low stock, expired, expiring soon). Admin only.</summary>
public sealed class MedicinesReportProvider : IReportProvider
{
    private readonly AppDbContext _db;
    public MedicinesReportProvider(AppDbContext db) => _db = db;

    public ReportDefinition Definition { get; } = new(
        "medicines", "Medicine inventory", "Stock levels, value, expiry dates and alerts.", "bi-capsule",
        new[] { Roles.Admin }, ReportInputs.Status, StatusOptions: new[] { "LowStock" }, Order: 40);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var lowOnly = string.Equals(p.Status, "LowStock", StringComparison.OrdinalIgnoreCase);
        var query = _db.Medicines.AsNoTracking().AsQueryable();
        if (lowOnly) query = query.Where(m => m.QuantityInStock <= m.ReorderLevel);
        var list = await query.OrderBy(m => m.Name).Take(ReportLimits.MaxRows).ToListAsync();

        var today = ClinicTime.Today.ToDateTime(TimeOnly.MinValue);
        string Alert(Medicine m) =>
            m.ExpiryDate is { } e && e < today ? "Expired"
            : m.QuantityInStock == 0 ? "Out of stock"
            : m.QuantityInStock <= m.ReorderLevel ? "Low stock"
            : m.ExpiryDate is { } e2 && e2 <= today.AddDays(30) ? "Expiring soon" : "OK";

        var t = new ReportTable().AddColumn("Medicine", weight: 2).AddColumn("Generic", weight: 1.5).AddColumn("Strength").AddColumn("Form")
            .AddColumn("Batch").AddColumn("Supplier", weight: 1.5).AddColumn("In stock", ColumnType.Number).AddColumn("Reorder at", ColumnType.Number)
            .AddColumn("Unit price", ColumnType.Money).AddColumn("Stock value", ColumnType.Money).AddColumn("Expiry", ColumnType.Date).AddColumn("Alert");
        foreach (var m in list)
            t.AddRow(m.Name, m.GenericName ?? "", m.Strength ?? "", m.DosageForm, m.BatchNumber ?? "", m.SupplierName ?? "",
                     m.QuantityInStock, m.ReorderLevel, m.UnitPrice, m.QuantityInStock * m.UnitPrice, m.ExpiryDate, Alert(m));
        t.TotalsRow = new object?[] { "Total", null, null, null, null, null, list.Sum(m => m.QuantityInStock), null, null, list.Sum(m => m.QuantityInStock * m.UnitPrice), null, null };

        var doc = new ReportDocument { Title = "Medicine inventory", FileName = "medicine-inventory", Landscape = true };
        doc.Details.Add(new ReportLine("Filter", lowOnly ? "Low-stock only" : "All medicines"));
        doc.Details.Add(new ReportLine("Medicines", list.Count.ToString()));
        var section = new ReportSection { Heading = "Stock", Table = t };
        section.Lines.Add(new ReportLine("Low or out of stock", list.Count(m => m.QuantityInStock <= m.ReorderLevel).ToString()));
        section.Lines.Add(new ReportLine("Total stock value", list.Sum(m => m.QuantityInStock * m.UnitPrice).Money(), Emphasis: true));
        if (list.Count >= ReportLimits.MaxRows) section.Note = ReportLimits.CapNote;
        doc.Sections.Add(section);
        return doc;
    }
}

/// <summary>Bed and cabin availability with current patients. Admin and doctors.</summary>
public sealed class BedsReportProvider : IReportProvider
{
    private readonly IBedService _beds;
    public BedsReportProvider(IBedService beds) => _beds = beds;

    public ReportDefinition Definition { get; } = new(
        "beds", "Bed & cabin availability", "All beds and cabins with status and current patient.", "bi-hospital",
        new[] { Roles.Admin, Roles.Doctor }, ReportInputs.None, Order: 50);

    public async Task<ReportDocument> BuildAsync(ReportParams p, ReportContext ctx)
    {
        var index = await _beds.GetIndexAsync(new BedFilter(), canManage: false);
        var s = index.Summary;

        var t = new ReportTable().AddColumn("Number").AddColumn("Type").AddColumn("Ward", weight: 2).AddColumn("Rate / day", ColumnType.Money)
            .AddColumn("Status").AddColumn("Patient", weight: 2).AddColumn("Admitted", ColumnType.DateTime, 1.4);
        foreach (var b in index.Items)
            t.AddRow(b.BedNumber, b.Type.ToString(), b.Ward, b.DailyRate, b.Status.ToString(), b.PatientName ?? "-", b.AdmittedAt);

        var doc = new ReportDocument { Title = "Bed & cabin availability", FileName = "beds-and-cabins" };
        doc.Details.Add(new ReportLine("Beds free", $"{s.AvailableBeds} of {s.TotalBeds}"));
        doc.Details.Add(new ReportLine("Cabins free", $"{s.AvailableCabins} of {s.TotalCabins}"));
        doc.Details.Add(new ReportLine("Occupied", s.Occupied.ToString()));
        doc.Details.Add(new ReportLine("Maintenance", s.Maintenance.ToString()));
        doc.Sections.Add(new ReportSection { Heading = "Beds and cabins", Table = t });
        return doc;
    }
}
