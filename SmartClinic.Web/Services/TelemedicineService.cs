using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

/// <summary>When the video room may be entered: 10 minutes before the slot until 30 minutes after it ends.</summary>
public static class TelemedicineWindow
{
    public const int EarlyMinutes = 10;
    public const int LateMinutes = 30;

    public static DateTime Opens(DateOnly date, TimeOnly start) => date.ToDateTime(start).AddMinutes(-EarlyMinutes);
    public static DateTime Closes(DateOnly date, TimeOnly end) => date.ToDateTime(end).AddMinutes(LateMinutes);

    public static bool IsOpen(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var now = ClinicTime.Now;
        return now >= Opens(date, start) && now <= Closes(date, end);
    }
}

public interface ITelemedicineService
{
    string NewMeetingUrl();
    Task<TelemedicineIndexViewModel> GetIndexAsync(string userId, string role, string? scope);
    Task<(ServiceResult Result, string? Url)> GetJoinUrlAsync(int appointmentId, string userId, string role);
    Task<(ServiceResult Result, TeleRoomViewModel? Room)> GetRoomAsync(int appointmentId, string userId, string role);
    Task<ServiceResult> RegenerateLinkAsync(int appointmentId, string userId, string role);
}

/// <summary>
/// Sprint 3 #7. The video link is a Jitsi Meet room (free, no account or API key). The room name is random, so the link
/// cannot be guessed; only the patient, the doctor and the admin ever get a Join button for it.
/// </summary>
public class TelemedicineService : ITelemedicineService
{
    private readonly IAppointmentRepository _appts;
    private readonly IConfiguration _cfg;
    private readonly UserManager<ApplicationUser> _users;

    public TelemedicineService(IAppointmentRepository appts, IConfiguration cfg, UserManager<ApplicationUser> users)
    {
        _appts = appts; _cfg = cfg; _users = users;
    }

    // meet.jit.si makes the first person sign in as moderator, so the default is a community Jitsi server that does not.
    private string BaseUrl => (_cfg["Telemedicine:BaseUrl"] ?? "https://meet.ffmuc.net").Trim().TrimEnd('/');

    public string NewMeetingUrl()
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(9)).ToLowerInvariant();
        return $"{BaseUrl}/SmartClinic-{token}";
    }

    /// <summary>Only the room name is stored for good: the server part always comes from settings, so changing Telemedicine:BaseUrl fixes old appointments too.</summary>
    private string Resolve(string stored)
    {
        var room = stored.TrimEnd('/');
        room = room[(room.LastIndexOf('/') + 1)..];
        return $"{BaseUrl}/{room}";
    }

    public async Task<TelemedicineIndexViewModel> GetIndexAsync(string userId, string role, string? scope)
    {
        var today = ClinicTime.Today;
        scope = scope == "past" ? "past" : "upcoming";

        var f = new AppointmentFilter { Mode = ConsultationMode.Video, ExcludeCancelled = true };
        if (role == Roles.Patient) f.PatientId = userId;
        else if (role == Roles.Doctor) f.DoctorId = userId;
        if (scope == "past") { f.To = today.AddDays(-1); f.Descending = true; } else f.From = today;

        var list = await _appts.QueryAsync(f);
        var items = list.Select(a =>
        {
            var active = a.Status == AppointmentStatus.Booked;
            var open = active && TelemedicineWindow.IsOpen(a.AppointmentDate, a.StartTime, a.EndTime);
            var opens = TelemedicineWindow.Opens(a.AppointmentDate, a.StartTime);
            return new TeleVisitItem
            {
                AppointmentId = a.Id,
                DoctorName = NameFormat.Doctor(a.Doctor?.FullName ?? "Doctor"), Specialty = a.Doctor?.Specialty,
                PatientName = a.Patient?.FullName ?? "Patient",
                Date = a.AppointmentDate, Start = a.StartTime, End = a.EndTime, Status = a.Status, Reason = a.Reason,
                CanJoin = open,
                OpensText = active && !open && opens > ClinicTime.Now
                    ? $"Opens {TimeOnly.FromDateTime(opens).Hm()}, {DateOnly.FromDateTime(opens).Pretty()}" : null,
                CanRegenerate = active && role != Roles.Patient && TelemedicineWindow.Closes(a.AppointmentDate, a.EndTime) > ClinicTime.Now
            };
        }).ToList();

        return new TelemedicineIndexViewModel { Role = role, Scope = scope, Items = items };
    }

    public async Task<(ServiceResult Result, string? Url)> GetJoinUrlAsync(int appointmentId, string userId, string role)
    {
        var a = await _appts.GetAsync(appointmentId);
        var allowed = a is not null && (role == Roles.Admin
            || (role == Roles.Doctor && a.DoctorId == userId) || (role == Roles.Patient && a.PatientId == userId));
        if (!allowed || a is null || a.Mode != ConsultationMode.Video || string.IsNullOrEmpty(a.MeetingUrl))
            return (ServiceResult.Fail("Video appointment not found."), null);
        if (a.Status != AppointmentStatus.Booked)
            return (ServiceResult.Fail("This appointment is no longer active."), null);

        if (!TelemedicineWindow.IsOpen(a.AppointmentDate, a.StartTime, a.EndTime))
        {
            var opens = TelemedicineWindow.Opens(a.AppointmentDate, a.StartTime);
            return (ServiceResult.Fail(opens > ClinicTime.Now
                ? $"The video room opens at {TimeOnly.FromDateTime(opens).Hm()} on {DateOnly.FromDateTime(opens).Pretty()}."
                : "The video room for this appointment has closed."), null);
        }
        return (ServiceResult.Ok(), Resolve(a.MeetingUrl));
    }

    public async Task<(ServiceResult Result, TeleRoomViewModel? Room)> GetRoomAsync(int appointmentId, string userId, string role)
    {
        var (result, url) = await GetJoinUrlAsync(appointmentId, userId, role);
        if (!result.Success || url is null) return (result, null);

        var a = (await _appts.GetAsync(appointmentId))!;
        var me = await _users.FindByIdAsync(userId);
        var doctor = await _users.FindByIdAsync(a.DoctorId);
        var patient = await _users.FindByIdAsync(a.PatientId);
        var doctorName = NameFormat.Doctor(doctor?.FullName ?? "Doctor");
        var patientName = patient?.FullName ?? "Patient";
        return (ServiceResult.Ok(), new TeleRoomViewModel
        {
            AppointmentId = a.Id, Url = url, Role = role,
            MyName = role == Roles.Doctor ? doctorName : me?.FullName ?? (role == Roles.Patient ? patientName : "Admin"),
            DoctorName = doctorName, PatientName = patientName,
            Date = a.AppointmentDate, Start = a.StartTime, End = a.EndTime,
            ClosesAt = TelemedicineWindow.Closes(a.AppointmentDate, a.EndTime)
        });
    }

    public async Task<ServiceResult> RegenerateLinkAsync(int appointmentId, string userId, string role)
    {
        var a = await _appts.GetAsync(appointmentId);
        var allowed = a is not null && (role == Roles.Admin || (role == Roles.Doctor && a.DoctorId == userId));
        if (!allowed || a is null || a.Mode != ConsultationMode.Video) return ServiceResult.Fail("Video appointment not found.");
        if (a.Status != AppointmentStatus.Booked) return ServiceResult.Fail("Only booked appointments can get a new link.");

        a.MeetingUrl = NewMeetingUrl();
        await _appts.SaveAsync();
        return ServiceResult.Ok();
    }
}
