using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

/// <summary>
/// Read-only queries used by the dashboard widgets (Sprint 2 #17). Everything is scoped by the caller's
/// own id, so a doctor or patient can never receive another person's numbers. Queries run one after another
/// (a DbContext is not safe to use in parallel).
/// </summary>
public interface IDashboardService
{
    Task<IReadOnlyList<DailyCount>> AppointmentsLastDaysAsync(int days);
    Task<IReadOnlyList<LowStockItem>> LowStockAsync(int take);
    Task<DoctorDay> DoctorDayAsync(string doctorId);
    Task<IReadOnlyList<ShiftLine>> ActiveShiftsAsync(string doctorId);
    Task<IReadOnlyList<LeaveLine>> UpcomingLeavesAsync(string doctorId, int take);
    Task<ProfileStatus> PatientProfileAsync(string patientId);
}

public class DashboardService : IDashboardService
{
    private readonly AppDbContext _db;
    private readonly IScheduleService _schedule;
    private readonly IAppointmentRepository _appts;

    public DashboardService(AppDbContext db, IScheduleService schedule, IAppointmentRepository appts)
    {
        _db = db; _schedule = schedule; _appts = appts;
    }

    // ------------------------------------------------------------------ admin
    public async Task<IReadOnlyList<DailyCount>> AppointmentsLastDaysAsync(int days)
    {
        var today = ClinicTime.Today;
        var from = today.AddDays(-(days - 1));

        var rows = await _db.Appointments.AsNoTracking()
            .Where(a => a.AppointmentDate >= from && a.AppointmentDate <= today && a.Status != AppointmentStatus.Cancelled)
            .GroupBy(a => a.AppointmentDate)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToListAsync();
        var lookup = rows.ToDictionary(r => r.Date, r => r.Count);

        var result = new List<DailyCount>(days);
        for (var i = 0; i < days; i++)
        {
            var d = from.AddDays(i);
            result.Add(new DailyCount(d.ToString("ddd d", CultureInfo.InvariantCulture), lookup.GetValueOrDefault(d)));
        }
        return result;
    }

    public async Task<IReadOnlyList<LowStockItem>> LowStockAsync(int take) =>
        await _db.Medicines.AsNoTracking()
            .Where(m => m.QuantityInStock <= m.ReorderLevel)
            .OrderBy(m => m.QuantityInStock).ThenBy(m => m.Name)
            .Take(take)
            .Select(m => new LowStockItem(m.Id, m.Name, m.Unit, m.QuantityInStock, m.ReorderLevel))
            .ToListAsync();

    // ------------------------------------------------------------------ doctor
    public async Task<DoctorDay> DoctorDayAsync(string doctorId)
    {
        var today = ClinicTime.Today;
        var day = await _schedule.GetDayScheduleAsync(doctorId, today);
        if (day.IsOnLeave) return new DoctorDay(true, day.LeaveReason, Array.Empty<TimelineSlot>());

        var appts = await _appts.QueryAsync(new AppointmentFilter
        {
            DoctorId = doctorId, From = today, To = today, ExcludeCancelled = true
        });
        var byStart = appts.GroupBy(a => a.StartTime).ToDictionary(g => g.Key, g => g.First());
        var now = ClinicTime.TimeNow;

        var slots = day.Slots.Select(s =>
        {
            if (!byStart.TryGetValue(s.Start, out var a))
                return new TimelineSlot(s.Start.Hm(), s.End.Hm(), s.End <= now ? "past" : "free", null);

            var state = a.Token?.Status switch
            {
                TokenStatus.InConsultation => "serving",
                TokenStatus.Completed => "done",
                TokenStatus.Waiting => "waiting",
                _ => a.Status == AppointmentStatus.Completed ? "done" : "booked"
            };
            return new TimelineSlot(s.Start.Hm(), s.End.Hm(), state, a.Patient?.FullName ?? "Patient");
        }).ToList();

        return new DoctorDay(false, null, slots);
    }

    public async Task<IReadOnlyList<ShiftLine>> ActiveShiftsAsync(string doctorId)
    {
        var today = ClinicTime.Today;
        var shifts = await _schedule.GetShiftsAsync(doctorId);
        return shifts.Where(s => s.IsActive && (s.ValidTo is null || s.ValidTo >= today))
            .OrderBy(s => ((int)s.DayOfWeek + 6) % 7).ThenBy(s => s.StartTime)   // Monday first
            .Select(s => new ShiftLine(s.DayOfWeek.ToString()[..3], $"{s.StartTime.Hm()} - {s.EndTime.Hm()}", s.SlotMinutes))
            .ToList();
    }

    public async Task<IReadOnlyList<LeaveLine>> UpcomingLeavesAsync(string doctorId, int take)
    {
        var today = ClinicTime.Today;
        var leaves = await _schedule.GetLeavesAsync(doctorId);
        return leaves.Where(l => l.EndDate >= today).OrderBy(l => l.StartDate).Take(take)
            .Select(l => new LeaveLine(
                l.StartDate == l.EndDate ? l.StartDate.Pretty() : $"{l.StartDate.Pretty()} - {l.EndDate.Pretty()}",
                l.LeaveType.ToString(), l.Reason))
            .ToList();
    }

    // ------------------------------------------------------------------ patient
    public async Task<ProfileStatus> PatientProfileAsync(string patientId)
    {
        var p = await _db.PatientProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == patientId);

        var checks = new (string Label, bool Done)[]
        {
            ("Date of birth", p?.DateOfBirth is not null),
            ("Gender", !string.IsNullOrWhiteSpace(p?.Gender)),
            ("Blood group", !string.IsNullOrWhiteSpace(p?.BloodGroup)),
            ("Address", !string.IsNullOrWhiteSpace(p?.Address)),
            ("Emergency contact name", !string.IsNullOrWhiteSpace(p?.EmergencyContactName)),
            ("Emergency contact phone", !string.IsNullOrWhiteSpace(p?.EmergencyContactPhone))
        };
        var done = checks.Count(c => c.Done);
        return new ProfileStatus(done * 100 / checks.Length, checks.Where(c => !c.Done).Select(c => c.Label).ToList());
    }
}
