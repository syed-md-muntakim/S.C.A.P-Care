using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface IAppointmentChangeRepository
{
    Task<Appointment?> GetAppointmentAsync(int id);
    Task<bool> HasVisitAsync(int appointmentId);
    Task<Invoice?> LiveInvoiceAsync(int appointmentId);
    Task<bool> PatientOverlapExceptAsync(string patientId, DateOnly date, TimeOnly start, TimeOnly end, int exceptId);
    Task<bool> PatientHasBookingWithDoctorExceptAsync(string patientId, string doctorId, DateOnly date, int exceptId);
    Task<bool> DoctorSlotTakenExceptAsync(string doctorId, DateOnly date, TimeOnly start, int exceptId);
    Task<int> DeleteReminderLogsAsync(int appointmentId);
    void Add(AppointmentChange change);
    Task<List<AppointmentChange>> SearchAsync(AppointmentChangeFilter filter);
    Task<AppointmentChange?> GetAsync(int id, bool track);
    Task SaveAsync();
}

public class AppointmentChangeRepository : IAppointmentChangeRepository
{
    private readonly AppDbContext _db;
    public AppointmentChangeRepository(AppDbContext db) => _db = db;

    public Task<Appointment?> GetAppointmentAsync(int id) =>
        _db.Appointments.Include(a => a.Token).Include(a => a.Patient).Include(a => a.Doctor).FirstOrDefaultAsync(a => a.Id == id);

    public Task<bool> HasVisitAsync(int appointmentId) => _db.VisitRecords.AnyAsync(v => v.AppointmentId == appointmentId);

    public Task<Invoice?> LiveInvoiceAsync(int appointmentId) =>
        _db.Invoices.FirstOrDefaultAsync(i => i.AppointmentId == appointmentId && i.Status != InvoiceStatus.Cancelled);

    public Task<bool> PatientOverlapExceptAsync(string patientId, DateOnly date, TimeOnly start, TimeOnly end, int exceptId) =>
        _db.Appointments.AnyAsync(a => a.Id != exceptId && a.PatientId == patientId && a.AppointmentDate == date
                                       && a.Status != AppointmentStatus.Cancelled && a.StartTime < end && start < a.EndTime);

    public Task<bool> PatientHasBookingWithDoctorExceptAsync(string patientId, string doctorId, DateOnly date, int exceptId) =>
        _db.Appointments.AnyAsync(a => a.Id != exceptId && a.PatientId == patientId && a.DoctorId == doctorId
                                       && a.AppointmentDate == date && a.Status != AppointmentStatus.Cancelled);

    public Task<bool> DoctorSlotTakenExceptAsync(string doctorId, DateOnly date, TimeOnly start, int exceptId) =>
        _db.Appointments.AnyAsync(a => a.Id != exceptId && a.DoctorId == doctorId && a.AppointmentDate == date
                                       && a.StartTime == start && a.Status != AppointmentStatus.Cancelled);

    /// <summary>After a move the patient should get the reminders for the new time again.</summary>
    public Task<int> DeleteReminderLogsAsync(int appointmentId) =>
        _db.NotificationLogs.IgnoreQueryFilters()
            .Where(n => n.AppointmentId == appointmentId && (n.Kind == NotificationKind.Reminder || n.Kind == NotificationKind.FinalReminder))
            .ExecuteDeleteAsync();

    public void Add(AppointmentChange change) => _db.AppointmentChanges.Add(change);

    public Task<List<AppointmentChange>> SearchAsync(AppointmentChangeFilter f)
    {
        var q = _db.AppointmentChanges.AsNoTracking()
            .Include(c => c.Appointment).ThenInclude(a => a!.Patient)
            .Include(c => c.Appointment).ThenInclude(a => a!.Doctor)
            .AsQueryable();
        if (f.DoctorId is not null) q = q.Where(c => c.Appointment!.DoctorId == f.DoctorId);
        if (f.Kind is { } kind) q = q.Where(c => c.Kind == kind);
        if (f.RefundPending) q = q.Where(c => c.RefundDue && c.RefundHandledAt == null);
        if (f.From is { } from) { var d = ClinicTime.ToUtc(from.ToDateTime(TimeOnly.MinValue)); q = q.Where(c => c.CreatedAt >= d); }
        if (f.To is { } to) { var d = ClinicTime.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)); q = q.Where(c => c.CreatedAt < d); }
        return q.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Take(f.Take).ToListAsync();
    }

    public Task<AppointmentChange?> GetAsync(int id, bool track) =>
        track ? _db.AppointmentChanges.FirstOrDefaultAsync(c => c.Id == id) : _db.AppointmentChanges.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);

    public Task SaveAsync() => _db.SaveChangesAsync();
}
