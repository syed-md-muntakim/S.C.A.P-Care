using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface ILabRepository
{
    Task<bool> AnyTestsAsync();
    Task<List<LabTest>> SearchTestsAsync(LabTestFilter filter, bool includeInactive);
    Task<LabTest?> GetTestAsync(int id);
    Task<List<LabTest>> GetTestsAsync(IEnumerable<int> ids);
    Task<List<string>> CategoriesAsync();
    Task<List<string>> SampleTypesAsync();
    Task<bool> CodeExistsAsync(string code, int? exceptId);
    void AddTest(LabTest test);
    void AddTests(IEnumerable<LabTest> tests);

    Task<List<LabOrder>> SearchOrdersAsync(LabOrderFilter filter);
    Task<LabOrder?> GetOrderAsync(int id, bool track);
    Task<List<LabOrder>> OrdersForVisitAsync(int visitId);
    Task<string> NextOrderNumberAsync(DateOnly date);
    void AddOrder(LabOrder order);
    void DiscardPendingAdds();
    Task SaveAsync();
}

public class LabRepository : ILabRepository
{
    private readonly AppDbContext _db;
    public LabRepository(AppDbContext db) => _db = db;

    // ------------------------------------------------------------------ catalog
    public Task<bool> AnyTestsAsync() => _db.LabTests.AnyAsync();

    public Task<List<LabTest>> SearchTestsAsync(LabTestFilter f, bool includeInactive)
    {
        var q = _db.LabTests.AsNoTracking().AsQueryable();
        if (!includeInactive) q = q.Where(t => t.IsActive);
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            q = q.Where(t => t.Name.Contains(term) || t.Code.Contains(term) || (t.Description != null && t.Description.Contains(term)));
        }
        if (!string.IsNullOrWhiteSpace(f.Category)) q = q.Where(t => t.Category == f.Category);
        if (!string.IsNullOrWhiteSpace(f.SampleType)) q = q.Where(t => t.SampleType == f.SampleType);
        if (f.MinPrice is { } min) q = q.Where(t => t.Price >= min);
        if (f.MaxPrice is { } max) q = q.Where(t => t.Price <= max);
        if (f.Fasting is { } fasting) q = q.Where(t => t.RequiresFasting == fasting);

        q = f.Sort switch
        {
            "name" => q.OrderBy(t => t.Name),
            "price" => q.OrderBy(t => t.Price).ThenBy(t => t.Name),
            "price_desc" => q.OrderByDescending(t => t.Price).ThenBy(t => t.Name),
            "turnaround" => q.OrderBy(t => t.TurnaroundHours).ThenBy(t => t.Name),
            _ => q.OrderBy(t => t.Category).ThenBy(t => t.Name)
        };
        return q.Take(500).ToListAsync();
    }

    public Task<LabTest?> GetTestAsync(int id) => _db.LabTests.FirstOrDefaultAsync(t => t.Id == id);

    public Task<List<LabTest>> GetTestsAsync(IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        return _db.LabTests.Where(t => list.Contains(t.Id)).OrderBy(t => t.Category).ThenBy(t => t.Name).ToListAsync();
    }

    public Task<List<string>> CategoriesAsync() =>
        _db.LabTests.AsNoTracking().Select(t => t.Category).Distinct().OrderBy(c => c).ToListAsync();

    public Task<List<string>> SampleTypesAsync() =>
        _db.LabTests.AsNoTracking().Select(t => t.SampleType).Distinct().OrderBy(c => c).ToListAsync();

    public Task<bool> CodeExistsAsync(string code, int? exceptId) =>
        _db.LabTests.AnyAsync(t => t.Code == code && (exceptId == null || t.Id != exceptId));

    public void AddTest(LabTest test) => _db.LabTests.Add(test);
    public void AddTests(IEnumerable<LabTest> tests) => _db.LabTests.AddRange(tests);

    // ------------------------------------------------------------------ orders
    public Task<List<LabOrder>> SearchOrdersAsync(LabOrderFilter f)
    {
        var q = _db.LabOrders.AsNoTracking().Include(o => o.Patient).Include(o => o.Doctor).Include(o => o.Items).AsQueryable();
        if (f.PatientId is not null) q = q.Where(o => o.PatientId == f.PatientId);
        if (f.DoctorId is not null) q = q.Where(o => o.DoctorId == f.DoctorId);
        if (f.Status is { } status) q = q.Where(o => o.Status == status);
        if (f.From is { } from) { var d = from.ToDateTime(TimeOnly.MinValue); q = q.Where(o => o.OrderedAt >= d); }
        if (f.To is { } to) { var d = to.AddDays(1).ToDateTime(TimeOnly.MinValue); q = q.Where(o => o.OrderedAt < d); }
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            q = q.Where(o => o.OrderNumber.Contains(term) || o.Patient!.FullName.Contains(term) || o.Patient.UserName!.Contains(term));
        }
        return q.OrderByDescending(o => o.OrderedAt).ThenByDescending(o => o.Id).Take(f.Take).ToListAsync();
    }

    public Task<LabOrder?> GetOrderAsync(int id, bool track)
    {
        var q = _db.LabOrders.Include(o => o.Items).Include(o => o.Patient).Include(o => o.Doctor).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(o => o.Id == id);
    }

    public Task<List<LabOrder>> OrdersForVisitAsync(int visitId) =>
        _db.LabOrders.AsNoTracking().Include(o => o.Items).Where(o => o.VisitRecordId == visitId)
            .OrderByDescending(o => o.OrderedAt).ToListAsync();

    public async Task<string> NextOrderNumberAsync(DateOnly date)
    {
        var prefix = $"LAB-{date:yyyyMM}-";
        var last = await _db.LabOrders.IgnoreQueryFilters()          // numbers are never reused
            .Where(o => o.OrderNumber.StartsWith(prefix))
            .OrderByDescending(o => o.OrderNumber).Select(o => o.OrderNumber).FirstOrDefaultAsync();
        var seq = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{seq:D4}";
    }

    public void AddOrder(LabOrder order) => _db.LabOrders.Add(order);

    public void DiscardPendingAdds()
    {
        foreach (var e in _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
            e.State = EntityState.Detached;
    }

    public Task SaveAsync() => _db.SaveChangesAsync();
}
