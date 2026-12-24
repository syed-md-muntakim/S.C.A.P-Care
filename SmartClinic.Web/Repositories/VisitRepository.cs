using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface IVisitRepository
{
    Task<VisitRecord?> GetAsync(int id, bool track);
    Task<VisitRecord?> ByAppointmentAsync(int appointmentId);
    Task<List<VisitRecord>> HistoryAsync(string patientId, VisitHistoryFilter filter, string? includeDraftsOfDoctorId);
    Task<Dictionary<string, (int Count, DateOnly Last)>> SummariesAsync(IEnumerable<string> patientIds);
    void Add(VisitRecord visit);
    void Detach(VisitRecord visit);
    Task SaveAsync();
}

public class VisitRepository : IVisitRepository
{
    private readonly AppDbContext _db;
    public VisitRepository(AppDbContext db) => _db = db;

    public Task<VisitRecord?> GetAsync(int id, bool track)
    {
        var q = _db.VisitRecords.Include(v => v.Patient).Include(v => v.Doctor).Include(v => v.Appointment).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(v => v.Id == id);
    }

    public Task<VisitRecord?> ByAppointmentAsync(int appointmentId) =>
        _db.VisitRecords.FirstOrDefaultAsync(v => v.AppointmentId == appointmentId);

    /// <summary>Finalized visits, plus (for a doctor) that doctor's own drafts.</summary>
    public Task<List<VisitRecord>> HistoryAsync(string patientId, VisitHistoryFilter f, string? includeDraftsOfDoctorId)
    {
        var q = _db.VisitRecords.AsNoTracking().Include(v => v.Doctor).Where(v => v.PatientId == patientId);
        q = includeDraftsOfDoctorId is null
            ? q.Where(v => v.Status == VisitStatus.Finalized)
            : q.Where(v => v.Status == VisitStatus.Finalized || v.DoctorId == includeDraftsOfDoctorId);

        if (f.From is { } from) q = q.Where(v => v.VisitDate >= from);
        if (f.To is { } to) q = q.Where(v => v.VisitDate <= to);
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            q = q.Where(v => (v.Diagnosis != null && v.Diagnosis.Contains(term)) || (v.ChiefComplaint != null && v.ChiefComplaint.Contains(term)));
        }
        return q.OrderByDescending(v => v.VisitDate).ThenByDescending(v => v.Id).Take(200).ToListAsync();
    }

    public async Task<Dictionary<string, (int Count, DateOnly Last)>> SummariesAsync(IEnumerable<string> patientIds)
    {
        var ids = patientIds.Distinct().ToList();
        var rows = await _db.VisitRecords.AsNoTracking().Where(v => ids.Contains(v.PatientId))
            .GroupBy(v => v.PatientId)
            .Select(g => new { PatientId = g.Key, Count = g.Count(), Last = g.Max(v => v.VisitDate) })
            .ToListAsync();
        return rows.ToDictionary(r => r.PatientId, r => (r.Count, r.Last));
    }

    public void Add(VisitRecord visit) => _db.VisitRecords.Add(visit);
    public void Detach(VisitRecord visit) => _db.Entry(visit).State = EntityState.Detached;
    public Task SaveAsync() => _db.SaveChangesAsync();
}
