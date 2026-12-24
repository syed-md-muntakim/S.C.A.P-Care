using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface IPaymentRepository
{
    Task<Payment?> GetAsync(int id, bool track);
    Task<Payment?> GetBySessionAsync(string sessionId);
    Task<List<Payment>> SearchAsync(PaymentFilter filter);
    Task<List<Payment>> PendingForInvoiceAsync(int invoiceId);
    Task<Payment?> LatestSucceededForInvoiceAsync(int invoiceId);
    Task<bool> IsSucceededAsync(int id);
    Task<string> NextReceiptNumberAsync(DateOnly date);
    void Add(Payment payment);
    Task SaveAsync();
}

public class PaymentRepository : IPaymentRepository
{
    private readonly AppDbContext _db;
    public PaymentRepository(AppDbContext db) => _db = db;

    public Task<Payment?> GetAsync(int id, bool track)
    {
        var q = _db.Payments.Include(p => p.Invoice).Include(p => p.Patient).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(p => p.Id == id);
    }

    public Task<Payment?> GetBySessionAsync(string sessionId) =>
        _db.Payments.Include(p => p.Invoice).Include(p => p.Patient).FirstOrDefaultAsync(p => p.StripeSessionId == sessionId);

    public Task<List<Payment>> SearchAsync(PaymentFilter f)
    {
        var q = _db.Payments.AsNoTracking().Include(p => p.Invoice).Include(p => p.Patient).AsQueryable();
        if (f.PatientId is not null) q = q.Where(p => p.PatientId == f.PatientId);
        if (f.Status is { } status) q = q.Where(p => p.Status == status);
        if (f.From is { } from) { var d = from.ToDateTime(TimeOnly.MinValue); q = q.Where(p => p.CreatedAt >= d); }
        if (f.To is { } to) { var d = to.AddDays(1).ToDateTime(TimeOnly.MinValue); q = q.Where(p => p.CreatedAt < d); }
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            q = q.Where(p => (p.ReceiptNumber != null && p.ReceiptNumber.Contains(term)) || p.Invoice!.InvoiceNumber.Contains(term)
                             || p.Patient!.FullName.Contains(term) || p.Patient.UserName!.Contains(term));
        }
        return q.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(f.Take).ToListAsync();
    }

    public Task<List<Payment>> PendingForInvoiceAsync(int invoiceId) =>
        _db.Payments.Where(p => p.InvoiceId == invoiceId && p.Status == PaymentStatus.Pending).ToListAsync();

    public Task<Payment?> LatestSucceededForInvoiceAsync(int invoiceId) =>
        _db.Payments.AsNoTracking().Where(p => p.InvoiceId == invoiceId && p.Status == PaymentStatus.Succeeded)
            .OrderByDescending(p => p.Id).FirstOrDefaultAsync();

    public Task<bool> IsSucceededAsync(int id) =>
        _db.Payments.AsNoTracking().AnyAsync(p => p.Id == id && p.Status == PaymentStatus.Succeeded);

    public async Task<string> NextReceiptNumberAsync(DateOnly date)
    {
        var prefix = $"RCT-{date:yyyyMM}-";
        var last = await _db.Payments.IgnoreQueryFilters()          // receipt numbers are never reused
            .Where(p => p.ReceiptNumber != null && p.ReceiptNumber.StartsWith(prefix))
            .OrderByDescending(p => p.ReceiptNumber).Select(p => p.ReceiptNumber).FirstOrDefaultAsync();
        var seq = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{seq:D4}";
    }

    public void Add(Payment payment) => _db.Payments.Add(payment);
    public Task SaveAsync() => _db.SaveChangesAsync();
}
