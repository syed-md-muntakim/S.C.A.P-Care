using SmartClinic.Web.Common;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Services;

/// <summary>
/// Sprint 4 #6: the clinic's cancel / reschedule rules. Values come from the "Policy" section of appsettings.json.
/// MinNoticeHours: a patient can no longer change a visit closer than this (admin and doctor still can).
/// FreeChangeHours: a patient change closer than this is "late": a reason is required and a paid invoice is not refunded.
/// MaxReschedules: how often a patient can move the same appointment (admin can go beyond it).
/// </summary>
public class AppointmentPolicy
{
    public int MinNoticeHours { get; set; } = 2;
    public int FreeChangeHours { get; set; } = 24;
    public int MaxReschedules { get; set; } = 2;
}

public sealed record ChangeCheck(bool Allowed, string? Reason, bool IsLate);

/// <summary>Pure rules, shared by the appointment list (buttons) and the change service (the real check).</summary>
public static class AppointmentRules
{
    public static DateTime StartOf(Appointment a) => a.AppointmentDate.ToDateTime(a.StartTime);

    public static double HoursLeft(Appointment a) => (StartOf(a) - ClinicTime.Now).TotalHours;

    public static ChangeCheck CanCancel(Appointment a, string role, AppointmentPolicy p)
    {
        if (a.Status != AppointmentStatus.Booked) return new(false, "Only a booked appointment can be cancelled.", false);
        var left = HoursLeft(a);
        if (left <= 0) return new(false, "This appointment has already started.", false);
        if (role == Roles.Doctor) return new(true, null, false);
        if (role == Roles.Patient && left < p.MinNoticeHours)
            return new(false, $"Online changes close {p.MinNoticeHours} hour(s) before the visit. Please call the clinic.", false);
        return new(true, null, left < p.FreeChangeHours);
    }

    public static ChangeCheck CanReschedule(Appointment a, string role, AppointmentPolicy p)
    {
        if (role == Roles.Doctor) return new(false, "Ask the front desk to move this appointment.", false);
        if (a.Status != AppointmentStatus.Booked) return new(false, "Only a booked appointment can be rescheduled.", false);
        var left = HoursLeft(a);
        if (left <= 0) return new(false, "This appointment has already started.", false);
        if (role == Roles.Patient)
        {
            if (left < p.MinNoticeHours) return new(false, $"Online changes close {p.MinNoticeHours} hour(s) before the visit. Please call the clinic.", false);
            if (a.RescheduleCount >= p.MaxReschedules) return new(false, $"An appointment can be rescheduled at most {p.MaxReschedules} time(s). Cancel it and book a new one, or call the clinic.", false);
        }
        return new(true, null, left < p.FreeChangeHours);
    }
}
