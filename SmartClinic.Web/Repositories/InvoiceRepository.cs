using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface IInvoiceRepository
{
    Task<Invoice?> GetAsync(int id, bool track);
    Task<List<Invoice>> SearchAsync(InvoiceFilter filter);
    Task<InvoiceSummary> SummaryAsync(DateOnly monthStart, DateOnly monthEnd);
    Task<List<Appointment>> BillableAppointmentsAsync(int take);
    Task<string?> LiveInvoiceNumberForAppointmentAsync(int appointmentId);
    Task<string> NextNumberAsync(DateOnly date);
    Task<List<string>> InsuranceProvidersAsync();
    void Add(Invoice invoice);
    void RemoveItems(IEnumerable<InvoiceItem> items);
    void DiscardPendingAdds();
    Task SaveAsync();
}

public class InvoiceRepository : IInvoiceRepository
{
    private readonly AppDbContext _db;
    public InvoiceRepository(AppDbContext db) => _db = db;

    public Task<Invoice?> GetAsync(int id, bool track)
    {
        var q = _db.Invoices.Include(i => i.Items).Include(i => i.Patient).Include(i => i.Doctor).Include(i => i.Appointment).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(i => i.Id == id);
    }

    public Task<List<Invoice>> SearchAsync(InvoiceFilter f)
    {
        var q = _db.Invoices.AsNoTracking().Include(i => i.Patient).Include(i => i.Doctor).AsQueryable();
        if (f.PatientId is not null) q = q.Where(i => i.PatientId == f.PatientId);
        if (f.Status is { } status) q = q.Where(i => i.Status == status);
        if (f.From is { } fromDate) q = q.Where(i => i.IssueDate >= fromDate);
        if (f.To is { } toDate) q = q.Where(i => i.IssueDate <= toDate);
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            q = q.Where(i => i.InvoiceNumber.Contains(term) || i.Patient!.FullName.Contains(term) || i.Patient.UserName!.Contains(term));
        }
        return q.OrderByDescending(i => i.IssueDate).ThenByDescending(i => i.Id).Take(f.Take).ToListAsync();
    }

    public async Task<InvoiceSummary> SummaryAsync(DateOnly monthStart, DateOnly monthEnd)
    {
        var live = _db.Invoices.AsNoTracking().Where(i => i.Status != InvoiceStatus.Cancelled);

        var billed = await live.Where(i => i.IssueDate >= monthStart && i.IssueDate <= monthEnd)
                               .SumAsync(i => i.Subtotal - i.DiscountAmount);
        var start = monthStart.ToDateTime(TimeOnly.MinValue);
        var end = monthEnd.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var collected = await live.Where(i => i.Status == InvoiceStatus.Paid && i.PaidAt >= start && i.PaidAt < end)
                                  .SumAsync(i => i.TotalPayable);
        var unpaid = live.Where(i => i.Status == InvoiceStatus.Unpaid);
        var outstanding = await unpaid.SumAsync(i => i.TotalPayable);
        var unpaidCount = await unpaid.CountAsync();
        var pending = live.Where(i => i.InsuranceStatus == InsuranceClaimStatus.Pending);

        return new InvoiceSummary(billed, collected, outstanding, unpaidCount,
            await pending.SumAsync(i => i.InsuranceAmount), await pending.CountAsync());
    }

    public Task<List<Appointment>> BillableAppointmentsAsync(int take)
    {
        var today = ClinicTime.Today;
        return _db.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor)
            .Where(a => a.Status != AppointmentStatus.Cancelled && a.AppointmentDate <= today
                        && !_db.Invoices.Any(i => i.AppointmentId == a.Id && i.Status != InvoiceStatus.Cancelled))
            .OrderByDescending(a => a.AppointmentDate).ThenByDescending(a => a.StartTime)
            .Take(take).ToListAsync();
    }

    public Task<string?> LiveInvoiceNumberForAppointmentAsync(int appointmentId) =>
        _db.Invoices.Where(i => i.AppointmentId == appointmentId && i.Status != InvoiceStatus.Cancelled)
            .Select(i => (string?)i.InvoiceNumber).FirstOrDefaultAsync();

    public async Task<string> NextNumberAsync(DateOnly date)
    {
        var prefix = $"INV-{date:yyyyMM}-";
        var last = await _db.Invoices.IgnoreQueryFilters()          // include soft-deleted: numbers are never reused
            .Where(i => i.InvoiceNumber.StartsWith(prefix))
            .OrderByDescending(i => i.InvoiceNumber).Select(i => i.InvoiceNumber).FirstOrDefaultAsync();
        var seq = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{seq:D4}";
    }

    public Task<List<string>> InsuranceProvidersAsync() =>
        _db.Invoices.AsNoTracking().Where(i => i.InsuranceProvider != null)
            .Select(i => i.InsuranceProvider!).Distinct().OrderBy(p => p).Take(30).ToListAsync();

    public void Add(Invoice invoice) => _db.Invoices.Add(invoice);
    public void RemoveItems(IEnumerable<InvoiceItem> items) => _db.InvoiceItems.RemoveRange(items);

    public void DiscardPendingAdds()
    {
        foreach (var e in _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
            e.State = EntityState.Detached;
    }

    public Task SaveAsync() => _db.SaveChangesAsync();
}
