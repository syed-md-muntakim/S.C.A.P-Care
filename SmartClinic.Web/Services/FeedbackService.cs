using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface IFeedbackService
{
    Task<FeedbackIndexViewModel> GetIndexAsync(FeedbackFilter filter, string userId, string role);
    Task<(FeedbackFormViewModel? Form, string? Error)> GetFormAsync(int appointmentId, string patientId);
    Task<ServiceResult> SaveAsync(FeedbackFormViewModel model, string patientId);
    Task<ServiceResult> ReplyAsync(int id, string? reply, string doctorId);
    Task<ServiceResult> SetHiddenAsync(int id, bool hidden, string? reason);
}

/// <summary>
/// Sprint 4 #14. A patient rates a completed appointment (1-5 stars and an optional comment; a low rating needs a comment).
/// The review can be edited for 7 days as long as the doctor has not replied. The doctor sees the reviews about them and can reply once.
/// Admin sees everything and can hide a review that breaks the rules; hidden reviews are left out of averages.
/// </summary>
public class FeedbackService : IFeedbackService
{
    public const int EditWindowDays = 7;
    private const string Stale = "This review was changed by someone else. Please reload and try again.";

    private readonly IFeedbackRepository _repo;
    private readonly IAppointmentRepository _appts;
    private readonly UserManager<ApplicationUser> _users;

    public FeedbackService(IFeedbackRepository repo, IAppointmentRepository appts, UserManager<ApplicationUser> users)
    {
        _repo = repo; _appts = appts; _users = users;
    }

    // ------------------------------------------------------------------ lists
    public async Task<FeedbackIndexViewModel> GetIndexAsync(FeedbackFilter f, string userId, string role)
    {
        f.PatientId = role == Roles.Patient ? userId : null;
        if (role == Roles.Doctor) f.DoctorId = userId;
        else if (role == Roles.Patient) f.DoctorId = null;

        if (role == Roles.Admin)
        {
            f.Visibility = f.Visibility is "visible" or "hidden" ? f.Visibility : "all";
            f.Hidden = f.Visibility == "visible" ? false : f.Visibility == "hidden" ? true : null;
        }
        else f.Hidden = role == Roles.Doctor ? false : null;       // a doctor never sees hidden reviews; a patient sees all of their own

        var list = await _repo.SearchAsync(f);
        var today = ClinicTime.Today;

        var vm = new FeedbackIndexViewModel
        {
            Role = role, Filter = f,
            Items = list.Select(x => new FeedbackListItem
            {
                Id = x.Id, AppointmentId = x.AppointmentId, Rating = x.Rating, Comment = x.Comment,
                PatientName = role == Roles.Doctor && x.IsAnonymous ? "Anonymous patient" : x.Patient?.FullName ?? "Patient",
                DoctorName = NameFormat.Doctor(x.Doctor?.FullName ?? "Doctor"), Specialty = x.Doctor?.Specialty,
                VisitDate = x.Appointment?.AppointmentDate ?? DateOnly.FromDateTime(x.CreatedAt),
                CreatedAt = ClinicTime.FromUtc(x.CreatedAt), DoctorReply = x.DoctorReply, RepliedAt = x.RepliedAt is { } r ? ClinicTime.FromUtc(r) : null,
                IsHidden = x.IsHidden, HiddenReason = role == Roles.Patient ? null : x.HiddenReason,
                CanEdit = role == Roles.Patient && x.DoctorReply is null && x.CreatedAt.AddDays(EditWindowDays) > DateTime.UtcNow,
                CanReply = role == Roles.Doctor && x.DoctorReply is null,
                CanModerate = role == Roles.Admin
            }).ToList()
        };

        if (role != Roles.Patient)
        {
            vm.Distribution = await _repo.DistributionAsync(role == Roles.Doctor ? userId : f.DoctorId);
            vm.Count = vm.Distribution.Sum();
            vm.Average = vm.Count == 0 ? 0 : Math.Round(Enumerable.Range(0, 5).Sum(i => (i + 1) * vm.Distribution[i]) / (double)vm.Count, 2);
        }
        if (role == Roles.Admin) vm.Doctors = (await _users.GetUsersInRoleAsync(Roles.Doctor)).OrderBy(d => d.FullName)
            .Select(d => new SelectListItem(NameFormat.Doctor(d.FullName), d.Id, d.Id == f.DoctorId)).ToList();

        if (role == Roles.Patient)
        {
            var done = await _appts.QueryAsync(new AppointmentFilter { PatientId = userId, Status = AppointmentStatus.Completed, Descending = true, Take = 50 });
            var rated = await _repo.RatedAppointmentIdsAsync(done.Select(a => a.Id));
            vm.Pending = done.Where(a => !rated.Contains(a.Id)).Select(a => new RateableVisit
            {
                AppointmentId = a.Id, DoctorName = NameFormat.Doctor(a.Doctor?.FullName ?? "Doctor"), Specialty = a.Doctor?.Specialty, Date = a.AppointmentDate
            }).ToList();
        }
        return vm;
    }

    // ------------------------------------------------------------------ patient: rate / edit
    public async Task<(FeedbackFormViewModel? Form, string? Error)> GetFormAsync(int appointmentId, string patientId)
    {
        var (appt, error) = await LoadAppointmentAsync(appointmentId, patientId);
        if (appt is null) return (null, error);

        var existing = await _repo.ByAppointmentAsync(appointmentId, track: false);
        if (existing is not null && !CanEdit(existing)) return (null, "This review can no longer be changed.");

        var doctor = await _users.FindByIdAsync(appt.DoctorId);
        return (new FeedbackFormViewModel
        {
            AppointmentId = appointmentId, Rating = existing?.Rating ?? 0, Comment = existing?.Comment, IsAnonymous = existing?.IsAnonymous ?? false,
            DoctorName = NameFormat.Doctor(doctor?.FullName ?? "Doctor"), Specialty = doctor?.Specialty, Date = appt.AppointmentDate, IsEdit = existing is not null
        }, null);
    }

    public async Task<ServiceResult> SaveAsync(FeedbackFormViewModel m, string patientId)
    {
        var (appt, error) = await LoadAppointmentAsync(m.AppointmentId, patientId);
        if (appt is null) return ServiceResult.Fail(error!);

        var comment = string.IsNullOrWhiteSpace(m.Comment) ? null : m.Comment.Trim();
        if (m.Rating <= 2 && comment is null) return ServiceResult.Fail("Please tell us what went wrong so the clinic can improve.");

        var existing = await _repo.ByAppointmentAsync(m.AppointmentId, track: true);
        if (existing is null)
        {
            _repo.Add(new Feedback
            {
                AppointmentId = appt.Id, PatientId = patientId, DoctorId = appt.DoctorId,
                Rating = m.Rating, Comment = comment, IsAnonymous = m.IsAnonymous
            });
        }
        else
        {
            if (!CanEdit(existing)) return ServiceResult.Fail("This review can no longer be changed.");
            existing.Rating = m.Rating; existing.Comment = comment; existing.IsAnonymous = m.IsAnonymous;
        }

        try { await _repo.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail("A review for this appointment already exists. Please reload."); }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ doctor: reply once
    public async Task<ServiceResult> ReplyAsync(int id, string? reply, string doctorId)
    {
        reply = reply?.Trim();
        if (string.IsNullOrEmpty(reply)) return ServiceResult.Fail("Write a reply first.");
        if (reply.Length > 1000) return ServiceResult.Fail("The reply can have at most 1000 characters.");

        var f = await _repo.GetAsync(id, track: true);
        if (f is null || f.DoctorId != doctorId || f.IsHidden) return ServiceResult.Fail("Review not found.");
        if (f.DoctorReply is not null) return ServiceResult.Fail("You have already replied to this review.");

        f.DoctorReply = reply; f.RepliedAt = DateTime.UtcNow;
        try { await _repo.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ admin: moderation
    public async Task<ServiceResult> SetHiddenAsync(int id, bool hidden, string? reason)
    {
        var f = await _repo.GetAsync(id, track: true);
        if (f is null) return ServiceResult.Fail("Review not found.");
        if (hidden && string.IsNullOrWhiteSpace(reason)) return ServiceResult.Fail("Give a reason for hiding the review.");

        f.IsHidden = hidden;
        f.HiddenReason = hidden ? Trim(reason!.Trim(), 300) : null;
        try { await _repo.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ helpers
    private async Task<(Appointment? Appt, string? Error)> LoadAppointmentAsync(int appointmentId, string patientId)
    {
        var a = await _appts.GetAsync(appointmentId);
        if (a is null || a.PatientId != patientId) return (null, "Appointment not found.");
        if (a.Status != AppointmentStatus.Completed) return (null, "You can rate an appointment after the visit is completed.");
        return (a, null);
    }

    private static bool CanEdit(Feedback f) => f.DoctorReply is null && f.CreatedAt.AddDays(EditWindowDays) > DateTime.UtcNow;
    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];
}
