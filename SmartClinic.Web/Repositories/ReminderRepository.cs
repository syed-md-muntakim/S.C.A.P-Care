using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface IReminderRepository
{
    Task<List<Appointment>> CandidatesAsync(DateOnly from, DateOnly to, DateTime createdAfterUtc, int take);
    Task<List<NotificationLog>> ForAppointmentsAsync(IEnumerable<int> appointmentIds);
    Task<List<NotificationLog>> SearchAsync(ReminderFilter filter);
    Task<ReminderSummary> SummaryAsync(DateTime sinceUtc);
    void Add(NotificationLog log);
    void Detach(NotificationLog log);
    Task SaveAsync();
}

public class ReminderRepository : IReminderRepository
{
    private readonly AppDbContext _db;
    public ReminderRepository(AppDbContext db) => _db = db;

    /// <summary>Booked appointments that may need a message: starting inside the window, or booked recently (confirmation).</summary>
    public Task<List<Appointment>> CandidatesAsync(DateOnly from, DateOnly to, DateTime createdAfterUtc, int take) =>
        _db.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor)
            .Where(a => a.Status == AppointmentStatus.Booked && a.AppointmentDate >= from
                        && (a.AppointmentDate <= to || a.CreatedAt >= createdAfterUtc))
            .OrderBy(a => a.AppointmentDate).ThenBy(a => a.StartTime)
            .Take(take).ToListAsync();

    public Task<List<NotificationLog>> ForAppointmentsAsync(IEnumerable<int> appointmentIds)
    {
        var ids = appointmentIds.Distinct().ToList();
        return _db.NotificationLogs.Where(n => ids.Contains(n.AppointmentId)).ToListAsync();
    }

    public Task<List<NotificationLog>> SearchAsync(ReminderFilter f)
    {
        var q = _db.NotificationLogs.AsNoTracking().Include(n => n.Appointment).ThenInclude(a => a!.Patient).AsQueryable();
        if (f.Status is { } status) q = q.Where(n => n.Status == status);
        if (f.Channel is { } channel) q = q.Where(n => n.Channel == channel);
        return q.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(f.Take).ToListAsync();
    }

    public async Task<ReminderSummary> SummaryAsync(DateTime sinceUtc)
    {
        var logs = _db.NotificationLogs.AsNoTracking();
        return new ReminderSummary(
            await logs.CountAsync(n => n.Status == NotificationStatus.Sent && n.CreatedAt >= sinceUtc),
            await logs.CountAsync(n => n.Status == NotificationStatus.Failed && n.CreatedAt >= sinceUtc),
            await logs.CountAsync(n => n.Status == NotificationStatus.Pending));
    }

    public void Add(NotificationLog log) => _db.NotificationLogs.Add(log);
    public void Detach(NotificationLog log) => _db.Entry(log).State = EntityState.Detached;
    public Task SaveAsync() => _db.SaveChangesAsync();
}
