using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public sealed record InvoiceTotals(decimal Subtotal, decimal Discount, decimal AfterDiscount, decimal Insurance, decimal Payable);
public sealed record BillingResult(bool Success, string? Error = null, int? InvoiceId = null)
{
    public static BillingResult Ok(int id) => new(true, null, id);
    public static BillingResult Fail(string error) => new(false, error);
}

/// <summary>
/// The one place where invoice money is calculated (the form's JavaScript preview mirrors these rules):
///   subtotal      = sum(quantity x unit price)
///   discount      = percent of subtotal, or a fixed amount (never more than the subtotal)
///   insurance     = coverage % of (subtotal - discount), capped by the coverage limit when one is set
///   patient pays  = subtotal - discount - insurance
/// </summary>
public static class InvoiceCalculator
{
    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static InvoiceTotals Calculate(IEnumerable<(int Quantity, decimal UnitPrice)> lines, DiscountType type, decimal discountValue,
                                          decimal coveragePercent, decimal? coverageLimit)
    {
        var subtotal = Round(lines.Sum(l => l.Quantity * l.UnitPrice));

        var discount = type switch
        {
            DiscountType.Percent => Round(subtotal * Math.Clamp(discountValue, 0, 100) / 100),
            DiscountType.Fixed => Math.Min(Round(Math.Max(discountValue, 0)), subtotal),
            _ => 0m
        };
        var after = subtotal - discount;

        var insurance = Round(after * Math.Clamp(coveragePercent, 0, 100) / 100);
        if (coverageLimit is > 0) insurance = Math.Min(insurance, coverageLimit.Value);
        insurance = Math.Min(insurance, after);

        return new InvoiceTotals(subtotal, discount, after, insurance, after - insurance);
    }
}

public interface IBillingService
{
    Task<BillingIndexViewModel> GetIndexAsync(InvoiceFilter filter);
    Task<List<InvoiceListItem>> ListAsync(InvoiceFilter filter);   // used by report export
    Task<(InvoiceFormViewModel? Form, string? Error)> NewFormAsync(int? appointmentId, string? patientId);
    Task<InvoiceFormViewModel?> EditFormAsync(int id);
    Task FillListsAsync(InvoiceFormViewModel model);
    Task<BillingResult> CreateAsync(InvoiceFormViewModel model, string actorId);
    Task<ServiceResult> UpdateAsync(InvoiceFormViewModel model);
    Task<InvoiceDetailsViewModel?> GetDetailsAsync(int id, string userId, bool isAdmin);
    Task<ServiceResult> MarkPaidAsync(PayInvoiceModel model);
    Task<ServiceResult> CancelAsync(int id);
    Task<ServiceResult> SettleInsuranceAsync(int id);
    Task<List<InvoiceListItem>> MyInvoicesAsync(string patientId);
    Task<UnpaidInvoicesViewModel> UnpaidForPatientAsync(string patientId);
    Task<BillingOverviewViewModel> GetOverviewAsync();
}

public class BillingService : IBillingService
{
    private const string Stale = "This invoice was changed by someone else. Please reload and try again.";
    private readonly IInvoiceRepository _invoices;
    private readonly IAppointmentRepository _appts;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IConfiguration _cfg;

    public BillingService(IInvoiceRepository invoices, IAppointmentRepository appts, UserManager<ApplicationUser> users, IConfiguration cfg)
    {
        _invoices = invoices; _appts = appts; _users = users; _cfg = cfg;
    }

    // Optional settings (appsettings.json -> "Billing"): DefaultConsultationFee, DueDays.
    private decimal DefaultFee => _cfg.GetValue<decimal?>("Billing:DefaultConsultationFee") ?? 500m;
    private int DueDays => _cfg.GetValue<int?>("Billing:DueDays") ?? 7;

    // ------------------------------------------------------------------ lists
    public async Task<BillingIndexViewModel> GetIndexAsync(InvoiceFilter f)
    {
        var today = ClinicTime.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var list = await _invoices.SearchAsync(f);
        var awaiting = await _invoices.BillableAppointmentsAsync(15);

        return new BillingIndexViewModel
        {
            Filter = f,
            Summary = await _invoices.SummaryAsync(monthStart, monthStart.AddMonths(1).AddDays(-1)),
            Items = list.Select(ToListItem).ToList(),
            Awaiting = awaiting.Select(a => new BillableAppointment
            {
                AppointmentId = a.Id, Date = a.AppointmentDate.Pretty(), Time = a.StartTime.Hm(),
                PatientName = a.Patient?.FullName ?? "Patient", DoctorName = NameFormat.Doctor(a.Doctor?.FullName ?? "Doctor"), Status = a.Status
            }).ToList()
        };
    }

    public async Task<List<InvoiceListItem>> ListAsync(InvoiceFilter filter) =>
        (await _invoices.SearchAsync(filter)).Select(ToListItem).ToList();

    public async Task<List<InvoiceListItem>> MyInvoicesAsync(string patientId) =>
        (await _invoices.SearchAsync(new InvoiceFilter { PatientId = patientId })).Select(ToListItem).ToList();

    public async Task<UnpaidInvoicesViewModel> UnpaidForPatientAsync(string patientId)
    {
        var list = await _invoices.SearchAsync(new InvoiceFilter { PatientId = patientId, Status = InvoiceStatus.Unpaid });
        return new UnpaidInvoicesViewModel { TotalDue = list.Sum(i => i.TotalPayable), Items = list.Take(5).Select(ToListItem).ToList() };
    }

    public async Task<BillingOverviewViewModel> GetOverviewAsync()
    {
        var today = ClinicTime.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        return new BillingOverviewViewModel
        {
            Summary = await _invoices.SummaryAsync(monthStart, monthStart.AddMonths(1).AddDays(-1)),
            Recent = (await _invoices.SearchAsync(new InvoiceFilter { Take = 5 })).Select(ToListItem).ToList()
        };
    }

    // ------------------------------------------------------------------ form
    public async Task<(InvoiceFormViewModel? Form, string? Error)> NewFormAsync(int? appointmentId, string? patientId)
    {
        var form = new InvoiceFormViewModel { DueDate = ClinicTime.Today.AddDays(DueDays) };

        if (appointmentId is { } apptId)
        {
            var appt = await _appts.GetAsync(apptId);
            if (appt is null || appt.Status == AppointmentStatus.Cancelled) return (null, "Appointment not found or cancelled.");
            var existing = await _invoices.LiveInvoiceNumberForAppointmentAsync(apptId);
            if (existing is not null) return (null, $"Invoice {existing} already exists for this appointment.");

            var patient = await _users.FindByIdAsync(appt.PatientId);
            var doctor = await _users.FindByIdAsync(appt.DoctorId);
            var doctorName = NameFormat.Doctor(doctor?.FullName ?? "Doctor");

            form.AppointmentId = appt.Id; form.PatientId = appt.PatientId; form.DoctorId = appt.DoctorId;
            form.PatientName = patient?.FullName;
            form.VisitSummary = $"{doctorName} - {appt.AppointmentDate.Pretty()} {appt.StartTime.Hm()}";
            form.Items.Add(new InvoiceItemInput
            {
                Category = InvoiceItemCategory.Consultation, Quantity = 1, UnitPrice = DefaultFee,
                Description = $"Consultation: {doctorName} ({appt.AppointmentDate.Pretty()})"
            });
        }
        else
        {
            form.PatientId = patientId;
            form.Items.Add(new InvoiceItemInput { Category = InvoiceItemCategory.Other });
        }

        await FillListsAsync(form);
        return (form, null);
    }

    public async Task<InvoiceFormViewModel?> EditFormAsync(int id)
    {
        var inv = await _invoices.GetAsync(id, track: false);
        if (inv is null || inv.Status != InvoiceStatus.Unpaid) return null;

        var form = new InvoiceFormViewModel
        {
            Id = inv.Id, Number = inv.InvoiceNumber, PatientId = inv.PatientId, AppointmentId = inv.AppointmentId, DoctorId = inv.DoctorId,
            PatientName = inv.Patient?.FullName,
            VisitSummary = inv.Appointment is null ? null
                : $"{NameFormat.Doctor(inv.Doctor?.FullName ?? "Doctor")} - {inv.Appointment.AppointmentDate.Pretty()} {inv.Appointment.StartTime.Hm()}",
            DueDate = inv.DueDate,
            Items = inv.Items.OrderBy(i => i.Id).Select(i => new InvoiceItemInput
                { Category = i.Category, Description = i.Description, Quantity = i.Quantity, UnitPrice = i.UnitPrice }).ToList(),
            DiscountType = inv.DiscountType, DiscountValue = inv.DiscountValue, DiscountReason = inv.DiscountReason,
            InsuranceProvider = inv.InsuranceProvider, InsurancePolicyNumber = inv.InsurancePolicyNumber,
            InsuranceCoveragePercent = inv.InsuranceCoveragePercent, InsuranceCoverageLimit = inv.InsuranceCoverageLimit,
            Notes = inv.Notes
        };
        await FillListsAsync(form);
        return form;
    }

    public async Task FillListsAsync(InvoiceFormViewModel m)
    {
        m.Providers = await _invoices.InsuranceProvidersAsync();
        if (!m.PatientLocked)
        {
            m.Patients = (await _users.GetUsersInRoleAsync(Roles.Patient)).Where(p => p.IsActive).OrderBy(p => p.FullName)
                .Select(p => new SelectListItem($"{p.FullName} ({p.UserName})", p.Id)).ToList();
        }
        else if (m.PatientName is null && m.PatientId is not null)
        {
            m.PatientName = (await _users.FindByIdAsync(m.PatientId))?.FullName;
        }
    }

    // ------------------------------------------------------------------ create / update
    public async Task<BillingResult> CreateAsync(InvoiceFormViewModel m, string actorId)
    {
        var invoice = new Invoice { IssueDate = ClinicTime.Today, CreatedById = actorId };

        if (m.AppointmentId is { } apptId)
        {
            var appt = await _appts.GetAsync(apptId);
            if (appt is null || appt.Status == AppointmentStatus.Cancelled) return BillingResult.Fail("Appointment not found or cancelled.");
            var existing = await _invoices.LiveInvoiceNumberForAppointmentAsync(apptId);
            if (existing is not null) return BillingResult.Fail($"Invoice {existing} already exists for this appointment.");
            invoice.AppointmentId = appt.Id; invoice.DoctorId = appt.DoctorId; invoice.PatientId = appt.PatientId;
        }
        else
        {
            var patient = m.PatientId is null ? null : await _users.FindByIdAsync(m.PatientId);
            if (patient is null || !patient.IsActive || !await _users.IsInRoleAsync(patient, Roles.Patient))
                return BillingResult.Fail("Select a valid, active patient.");
            invoice.PatientId = patient.Id;
        }

        var error = Apply(invoice, m, isNew: true);
        if (error is not null) return BillingResult.Fail(error);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            invoice.InvoiceNumber = await _invoices.NextNumberAsync(invoice.IssueDate);
            _invoices.Add(invoice);
            try
            {
                await _invoices.SaveAsync();
                return BillingResult.Ok(invoice.Id);
            }
            catch (DbUpdateException)
            {   // either the invoice number was taken a moment ago, or someone invoiced this appointment first
                _invoices.DiscardPendingAdds();
                if (invoice.AppointmentId is { } id && await _invoices.LiveInvoiceNumberForAppointmentAsync(id) is { } other)
                    return BillingResult.Fail($"Invoice {other} already exists for this appointment.");
            }
        }
        return BillingResult.Fail("Could not save the invoice right now. Please try again.");
    }

    public async Task<ServiceResult> UpdateAsync(InvoiceFormViewModel m)
    {
        if (m.Id is null) return ServiceResult.Fail("Invoice not found.");
        var inv = await _invoices.GetAsync(m.Id.Value, track: true);
        if (inv is null) return ServiceResult.Fail("Invoice not found.");
        if (inv.Status != InvoiceStatus.Unpaid) return ServiceResult.Fail("Only unpaid invoices can be edited.");

        var error = Apply(inv, m, isNew: false);
        if (error is not null) return ServiceResult.Fail(error);

        try { await _invoices.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    /// <summary>Copies the form onto the invoice, recalculates every total and sets the status. Returns an error message or null.</summary>
    private string? Apply(Invoice inv, InvoiceFormViewModel m, bool isNew)
    {
        if (m.Items.Count == 0) return "Add at least one line item.";
        foreach (var line in m.Items) line.UnitPrice = InvoiceCalculator.Round(line.UnitPrice);   // money has 2 decimals everywhere

        var subtotal = InvoiceCalculator.Round(m.Items.Sum(i => i.Quantity * i.UnitPrice));
        if (m.DiscountType == DiscountType.Percent && m.DiscountValue > 100) return "A percentage discount cannot be more than 100.";
        if (m.DiscountType == DiscountType.Fixed && m.DiscountValue > subtotal) return $"The discount cannot be more than the subtotal ({subtotal.Money()}).";
        if (m.DiscountType != DiscountType.None && m.DiscountValue <= 0) return "Enter a discount value, or choose 'No discount'.";
        if (m.InsuranceCoveragePercent > 0 && (string.IsNullOrWhiteSpace(m.InsuranceProvider) || string.IsNullOrWhiteSpace(m.InsurancePolicyNumber)))
            return "Insurance provider and policy number are required when a coverage percentage is entered.";
        var due = m.DueDate ?? inv.IssueDate.AddDays(DueDays);
        if (due < inv.IssueDate) return "The due date cannot be before the issue date.";

        // ---- fields
        inv.DueDate = due;
        inv.Notes = Clean(m.Notes);
        inv.DiscountType = m.DiscountType;
        inv.DiscountValue = m.DiscountType == DiscountType.None ? 0 : m.DiscountValue;
        inv.DiscountReason = m.DiscountType == DiscountType.None ? null : Clean(m.DiscountReason);

        var insured = m.InsuranceCoveragePercent > 0;
        inv.InsuranceProvider = insured ? m.InsuranceProvider!.Trim() : null;
        inv.InsurancePolicyNumber = insured ? m.InsurancePolicyNumber!.Trim() : null;
        inv.InsuranceCoveragePercent = insured ? m.InsuranceCoveragePercent : 0;
        inv.InsuranceCoverageLimit = insured && m.InsuranceCoverageLimit is > 0 ? m.InsuranceCoverageLimit : null;

        // ---- items (edit = replace)
        if (!isNew) _invoices.RemoveItems(inv.Items.ToList());
        foreach (var i in m.Items) inv.Items.Add(ToEntity(i));

        // ---- totals + status
        var t = InvoiceCalculator.Calculate(m.Items.Select(i => (i.Quantity, i.UnitPrice)), inv.DiscountType, inv.DiscountValue,
                                            inv.InsuranceCoveragePercent, inv.InsuranceCoverageLimit);
        inv.Subtotal = t.Subtotal; inv.DiscountAmount = t.Discount; inv.InsuranceAmount = t.Insurance; inv.TotalPayable = t.Payable;
        inv.InsuranceStatus = t.Insurance > 0 ? InsuranceClaimStatus.Pending : InsuranceClaimStatus.None;

        if (t.Payable == 0)
        {   // nothing for the patient to pay (fully discounted or fully insured)
            inv.Status = InvoiceStatus.Paid; inv.PaidAt = ClinicTime.Now; inv.PaymentMethod = t.Insurance > 0 ? "Insurance" : "Waived";
        }
        else { inv.Status = InvoiceStatus.Unpaid; inv.PaidAt = null; inv.PaymentMethod = null; }
        return null;
    }

    // ------------------------------------------------------------------ status changes
    public async Task<ServiceResult> MarkPaidAsync(PayInvoiceModel m)
    {
        var inv = await _invoices.GetAsync(m.Id, track: true);
        if (inv is null) return ServiceResult.Fail("Invoice not found.");
        if (inv.Status != InvoiceStatus.Unpaid) return ServiceResult.Fail("Only unpaid invoices can be marked as paid.");

        inv.Status = InvoiceStatus.Paid; inv.PaidAt = ClinicTime.Now;
        inv.PaymentMethod = m.Method; inv.PaymentReference = Clean(m.Reference);
        return await SaveAsync();
    }

    public async Task<ServiceResult> CancelAsync(int id)
    {
        var inv = await _invoices.GetAsync(id, track: true);
        if (inv is null) return ServiceResult.Fail("Invoice not found.");
        if (inv.Status != InvoiceStatus.Unpaid) return ServiceResult.Fail("Only unpaid invoices can be cancelled.");

        inv.Status = InvoiceStatus.Cancelled; inv.InsuranceStatus = InsuranceClaimStatus.None;
        return await SaveAsync();
    }

    public async Task<ServiceResult> SettleInsuranceAsync(int id)
    {
        var inv = await _invoices.GetAsync(id, track: true);
        if (inv is null || inv.Status == InvoiceStatus.Cancelled) return ServiceResult.Fail("Invoice not found.");
        if (inv.InsuranceStatus != InsuranceClaimStatus.Pending) return ServiceResult.Fail("There is no pending insurance claim on this invoice.");

        inv.InsuranceStatus = InsuranceClaimStatus.Settled;
        return await SaveAsync();
    }

    private async Task<ServiceResult> SaveAsync()
    {
        try { await _invoices.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ details (admin: any invoice, patient: only their own)
    public async Task<InvoiceDetailsViewModel?> GetDetailsAsync(int id, string userId, bool isAdmin)
    {
        var inv = await _invoices.GetAsync(id, track: false);
        if (inv is null || (!isAdmin && inv.PatientId != userId)) return null;

        return new InvoiceDetailsViewModel
        {
            Id = inv.Id, Number = inv.InvoiceNumber, Status = inv.Status, IssueDate = inv.IssueDate, DueDate = inv.DueDate,
            IsOverdue = inv.Status == InvoiceStatus.Unpaid && inv.DueDate < ClinicTime.Today,
            PatientName = inv.Patient?.FullName ?? "Patient", PatientUserName = inv.Patient?.UserName, PatientPhone = inv.Patient?.PhoneNumber,
            DoctorName = inv.Doctor is null ? null : NameFormat.Doctor(inv.Doctor.FullName),
            VisitSummary = inv.Appointment is null ? null : $"{inv.Appointment.AppointmentDate.Pretty()} at {inv.Appointment.StartTime.Hm()}",
            Items = inv.Items.OrderBy(i => i.Id).Select(i => new InvoiceLineView
                { Category = i.Category, Description = i.Description, Quantity = i.Quantity, UnitPrice = i.UnitPrice }).ToList(),
            DiscountType = inv.DiscountType, DiscountValue = inv.DiscountValue, DiscountReason = inv.DiscountReason,
            InsuranceProvider = inv.InsuranceProvider, InsurancePolicyNumber = inv.InsurancePolicyNumber,
            InsuranceCoveragePercent = inv.InsuranceCoveragePercent, InsuranceCoverageLimit = inv.InsuranceCoverageLimit,
            InsuranceStatus = inv.InsuranceStatus,
            Subtotal = inv.Subtotal, DiscountAmount = inv.DiscountAmount, InsuranceAmount = inv.InsuranceAmount, TotalPayable = inv.TotalPayable,
            PaidAt = inv.PaidAt?.ToString("dd MMM yyyy, HH:mm"), PaymentMethod = inv.PaymentMethod, PaymentReference = inv.PaymentReference,
            Notes = inv.Notes, CanManage = isAdmin
        };
    }

    // ------------------------------------------------------------------ helpers
    private static InvoiceListItem ToListItem(Invoice i) => new()
    {
        Id = i.Id, Number = i.InvoiceNumber, PatientName = i.Patient?.FullName ?? "Patient",
        DoctorName = i.Doctor is null ? null : NameFormat.Doctor(i.Doctor.FullName),
        IssueDate = i.IssueDate, DueDate = i.DueDate, Subtotal = i.Subtotal, DiscountAmount = i.DiscountAmount,
        InsuranceAmount = i.InsuranceAmount, TotalPayable = i.TotalPayable, Status = i.Status, InsuranceStatus = i.InsuranceStatus,
        IsOverdue = i.Status == InvoiceStatus.Unpaid && i.DueDate < ClinicTime.Today
    };

    private static InvoiceItem ToEntity(InvoiceItemInput i) => new()
    {
        Category = i.Category, Description = i.Description.Trim(), Quantity = i.Quantity, UnitPrice = InvoiceCalculator.Round(i.UnitPrice)
    };

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
