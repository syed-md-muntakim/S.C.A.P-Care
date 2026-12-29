using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface IFeedbackRepository
{
    Task<Feedback?> GetAsync(int id, bool track);
    Task<Feedback?> ByAppointmentAsync(int appointmentId, bool track);
    Task<List<Feedback>> SearchAsync(FeedbackFilter filter);
    Task<HashSet<int>> RatedAppointmentIdsAsync(IEnumerable<int> appointmentIds);
    Task<Dictionary<string, (double Average, int Count)>> DoctorStatsAsync(IEnumerable<string> doctorIds);
    Task<int[]> DistributionAsync(string? doctorId);
    void Add(Feedback feedback);
    Task SaveAsync();
}

public class FeedbackRepository : IFeedbackRepository
{
    private readonly AppDbContext _db;
    public FeedbackRepository(AppDbContext db) => _db = db;

    public Task<Feedback?> GetAsync(int id, bool track)
    {
        var q = _db.Feedbacks.Include(f => f.Doctor).Include(f => f.Patient).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(f => f.Id == id);
    }

    public Task<Feedback?> ByAppointmentAsync(int appointmentId, bool track)
    {
        var q = _db.Feedbacks.AsQueryable();
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(f => f.AppointmentId == appointmentId);
    }

    public Task<List<Feedback>> SearchAsync(FeedbackFilter f)
    {
        var q = _db.Feedbacks.AsNoTracking().Include(x => x.Doctor).Include(x => x.Patient).Include(x => x.Appointment).AsQueryable();
        if (f.DoctorId is not null) q = q.Where(x => x.DoctorId == f.DoctorId);
        if (f.PatientId is not null) q = q.Where(x => x.PatientId == f.PatientId);
        if (f.Rating is { } rating) q = q.Where(x => x.Rating == rating);
        if (f.Hidden is { } hidden) q = q.Where(x => x.IsHidden == hidden);
        if (f.From is { } from) { var d = ClinicTime.ToUtc(from.ToDateTime(TimeOnly.MinValue)); q = q.Where(x => x.CreatedAt >= d); }
        if (f.To is { } to) { var d = ClinicTime.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)); q = q.Where(x => x.CreatedAt < d); }
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            q = q.Where(x => (x.Comment != null && x.Comment.Contains(term)) || (x.DoctorReply != null && x.DoctorReply.Contains(term)));
        }
        return q.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(f.Take).ToListAsync();
    }

    public async Task<HashSet<int>> RatedAppointmentIdsAsync(IEnumerable<int> appointmentIds)
    {
        var ids = appointmentIds.Distinct().ToList();
        return (await _db.Feedbacks.AsNoTracking().Where(f => ids.Contains(f.AppointmentId)).Select(f => f.AppointmentId).ToListAsync()).ToHashSet();
    }

    /// <summary>Average and number of visible (not hidden) reviews per doctor.</summary>
    public async Task<Dictionary<string, (double Average, int Count)>> DoctorStatsAsync(IEnumerable<string> doctorIds)
    {
        var ids = doctorIds.Distinct().ToList();
        var rows = await _db.Feedbacks.AsNoTracking().Where(f => !f.IsHidden && ids.Contains(f.DoctorId))
            .GroupBy(f => f.DoctorId)
            .Select(g => new { DoctorId = g.Key, Avg = g.Average(x => (double)x.Rating), Count = g.Count() })
            .ToListAsync();
        return rows.ToDictionary(r => r.DoctorId, r => (r.Avg, r.Count));
    }

    /// <summary>Index 0 = number of 1-star reviews ... index 4 = number of 5-star reviews (visible reviews only).</summary>
    public async Task<int[]> DistributionAsync(string? doctorId)
    {
        var q = _db.Feedbacks.AsNoTracking().Where(f => !f.IsHidden);
        if (doctorId is not null) q = q.Where(f => f.DoctorId == doctorId);
        var rows = await q.GroupBy(f => f.Rating).Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync();
        var result = new int[5];
        foreach (var r in rows) if (r.Rating is >= 1 and <= 5) result[r.Rating - 1] = r.Count;
        return result;
    }

    public void Add(Feedback feedback) => _db.Feedbacks.Add(feedback);
    public Task SaveAsync() => _db.SaveChangesAsync();
}
