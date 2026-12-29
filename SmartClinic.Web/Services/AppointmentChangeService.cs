using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface IAppointmentChangeService
{
    Task<(CancelPageViewModel? Page, string? Error)> GetCancelPageAsync(int id, string userId, string role);
    Task<ServiceResult> CancelAsync(int id, string? reason, string userId, string role);
    Task<(ReschedulePageViewModel? Page, string? Error)> GetReschedulePageAsync(int id, string userId, string role);
    Task<ServiceResult> RescheduleAsync(int id, DateOnly date, TimeOnly start, string? reason, string userId, string role);
    Task<ServiceResult> MarkNoShowAsync(int id, string userId, string role);
    Task<AppointmentChangesViewModel> GetHistoryAsync(AppointmentChangeFilter filter, string userId, string role);
    Task<ServiceResult> MarkRefundHandledAsync(int changeId, string userId);
}

/// <summary>
/// Sprint 4 #6. Cancel and reschedule with the clinic policy (see AppointmentPolicy). A reschedule moves the same appointment, so the invoice,
/// the video room and the history stay together; it is checked again with all booking rules (shift, leave, conflicts).
/// Every change is written to the appointment history. Paid invoices are flagged "refund due" for the front desk; unpaid ones are cancelled.
/// </summary>
public class AppointmentChangeService : IAppointmentChangeService
{
    private const string Stale = "This appointment was changed by someone else. Please reload and try again.";

    private readonly IAppointmentChangeRepository _repo;
    private readonly IScheduleService _schedule;
    private readonly INotificationMailer _mail;
    private readonly AppointmentPolicy _policy;

    public AppointmentChangeService(IAppointmentChangeRepository repo, IScheduleService schedule, INotificationMailer mail, IOptions<AppointmentPolicy> policy)
    {
        _repo = repo; _schedule = schedule; _mail = mail; _policy = policy.Value;
    }

    // ------------------------------------------------------------------ cancel
    public async Task<(CancelPageViewModel? Page, string? Error)> GetCancelPageAsync(int id, string userId, string role)
    {
        var a = await _repo.GetAppointmentAsync(id);
        if (a is null || !CanTouch(a, userId, role)) return (null, "Appointment not found.");
        var check = AppointmentRules.CanCancel(a, role, _policy);
        if (!check.Allowed) return (null, check.Reason);

        var invoice = await _repo.LiveInvoiceAsync(a.Id);
        return (new CancelPageViewModel
        {
            Appointment = Summary(a), Role = role, IsLate = check.IsLate, ReasonRequired = check.IsLate,
            MoneyNote = MoneyNote(invoice, check.IsLate),
            PolicyNote = PolicyNote(role)
        }, null);
    }

    public async Task<ServiceResult> CancelAsync(int id, string? reason, string userId, string role)
    {
        var a = await _repo.GetAppointmentAsync(id);
        if (a is null || !CanTouch(a, userId, role)) return ServiceResult.Fail("Appointment not found.");
        var check = AppointmentRules.CanCancel(a, role, _policy);
        if (!check.Allowed) return ServiceResult.Fail(check.Reason!);
        if ((check.IsLate || role == Roles.Doctor) && string.IsNullOrWhiteSpace(reason))
            return ServiceResult.Fail(role == Roles.Doctor ? "Give the patient a reason for the cancellation." : "This is a late cancellation. Please give a reason.");

        var blocked = await BlockedAsync(a, role, forCancel: true);
        if (blocked is not null) return ServiceResult.Fail(blocked);

        var oldWhen = $"{a.AppointmentDate.Pretty()} at {a.StartTime.Hm()}";
        var trimmed = Trim(reason, 300);
        var invoice = await _repo.LiveInvoiceAsync(a.Id);
        var refundDue = false;
        if (invoice is not null)
        {
            if (invoice.Status == InvoiceStatus.Unpaid) invoice.Status = InvoiceStatus.Cancelled;
            else if (invoice.Status == InvoiceStatus.Paid) refundDue = !check.IsLate;     // late: the fee stays with the clinic
        }

        if (a.Token is { Status: TokenStatus.Waiting } t) t.Status = TokenStatus.Skipped;
        a.Status = AppointmentStatus.Cancelled;

        _repo.Add(new AppointmentChange
        {
            AppointmentId = a.Id, Kind = AppointmentChangeKind.Cancelled, ChangedById = userId, ChangedByRole = role,
            FromDate = a.AppointmentDate, FromStart = a.StartTime, Reason = trimmed, IsLate = check.IsLate, RefundDue = refundDue
        });

        try { await _repo.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }

        await NotifyAsync(a, role, "cancelled", trimmed, oldWhen, null);
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ reschedule
    public async Task<(ReschedulePageViewModel? Page, string? Error)> GetReschedulePageAsync(int id, string userId, string role)
    {
        var a = await _repo.GetAppointmentAsync(id);
        if (a is null || !CanTouch(a, userId, role)) return (null, "Appointment not found.");
        var check = AppointmentRules.CanReschedule(a, role, _policy);
        if (!check.Allowed) return (null, check.Reason);

        var blocked = await BlockedAsync(a, role, forCancel: false);
        if (blocked is not null) return (null, blocked);

        return (new ReschedulePageViewModel
        {
            Appointment = Summary(a), Role = role, DoctorId = a.DoctorId, IsLate = check.IsLate, ReasonRequired = check.IsLate,
            ChangesLeft = role == Roles.Patient ? Math.Max(0, _policy.MaxReschedules - a.RescheduleCount) : null,
            MinDate = ClinicTime.Today.Iso(), MaxDate = ClinicTime.Today.AddDays(IAppointmentService.MaxAdvanceDays).Iso(),
            PolicyNote = PolicyNote(role)
        }, null);
    }

    public async Task<ServiceResult> RescheduleAsync(int id, DateOnly date, TimeOnly start, string? reason, string userId, string role)
    {
        var a = await _repo.GetAppointmentAsync(id);
        if (a is null || !CanTouch(a, userId, role)) return ServiceResult.Fail("Appointment not found.");
        var check = AppointmentRules.CanReschedule(a, role, _policy);
        if (!check.Allowed) return ServiceResult.Fail(check.Reason!);
        if (check.IsLate && string.IsNullOrWhiteSpace(reason)) return ServiceResult.Fail("This is a late change. Please give a reason.");

        var blocked = await BlockedAsync(a, role, forCancel: false);
        if (blocked is not null) return ServiceResult.Fail(blocked);

        // the new time follows the same rules as a new booking
        var today = ClinicTime.Today;
        if (date < today) return ServiceResult.Fail("You cannot choose a date in the past.");
        if (date > today.AddDays(IAppointmentService.MaxAdvanceDays)) return ServiceResult.Fail($"Appointments can be booked up to {IAppointmentService.MaxAdvanceDays} days ahead.");
        if (date == a.AppointmentDate && start == a.StartTime) return ServiceResult.Fail("Choose a different date or time.");

        var day = await _schedule.GetDayScheduleAsync(a.DoctorId, date);
        if (day.IsOnLeave) return ServiceResult.Fail("The doctor is on leave on that date.");
        var slot = day.Slots.FirstOrDefault(s => s.Start == start);
        if (slot is null) return ServiceResult.Fail("That time is not an available slot for this doctor.");
        if (date == today && slot.Start <= ClinicTime.TimeNow) return ServiceResult.Fail("That time has already passed.");

        if (await _repo.DoctorSlotTakenExceptAsync(a.DoctorId, date, slot.Start, a.Id)) return ServiceResult.Fail("This slot is already booked. Please choose another time.");
        if (await _repo.PatientOverlapExceptAsync(a.PatientId, date, slot.Start, slot.End, a.Id)) return ServiceResult.Fail("The patient already has another appointment at this time.");
        if (await _repo.PatientHasBookingWithDoctorExceptAsync(a.PatientId, a.DoctorId, date, a.Id)) return ServiceResult.Fail("The patient already has an appointment with this doctor on that day.");

        var oldWhen = $"{a.AppointmentDate.Pretty()} at {a.StartTime.Hm()}";
        var trimmed = Trim(reason, 300);
        var change = new AppointmentChange
        {
            AppointmentId = a.Id, Kind = AppointmentChangeKind.Rescheduled, ChangedById = userId, ChangedByRole = role,
            FromDate = a.AppointmentDate, FromStart = a.StartTime, ToDate = date, ToStart = slot.Start, Reason = trimmed, IsLate = check.IsLate
        };

        a.AppointmentDate = date; a.StartTime = slot.Start; a.EndTime = slot.End; a.RescheduleCount++;
        if (a.Token is { Status: TokenStatus.Waiting } t) t.Status = TokenStatus.Skipped;     // admin moved a checked-in patient
        _repo.Add(change);

        try
        {
            await _repo.SaveAsync();
            await _repo.DeleteReminderLogsAsync(a.Id);        // reminders go out again for the new time
        }
        catch (DbUpdateException) { return ServiceResult.Fail("Someone just booked this slot. Please pick another time."); }

        await NotifyAsync(a, role, "rescheduled", trimmed, oldWhen, $"{date.Pretty()} at {slot.Start.Hm()}");
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ no-show (doctor or admin, after the start time)
    public async Task<ServiceResult> MarkNoShowAsync(int id, string userId, string role)
    {
        if (role == Roles.Patient) return ServiceResult.Fail("You cannot do this.");
        var a = await _repo.GetAppointmentAsync(id);
        if (a is null || !CanTouch(a, userId, role)) return ServiceResult.Fail("Appointment not found.");
        if (a.Status != AppointmentStatus.Booked) return ServiceResult.Fail("Only a booked appointment can be marked as a no-show.");
        if (AppointmentRules.HoursLeft(a) > 0) return ServiceResult.Fail("The appointment has not started yet.");
        if (a.Token is { Status: TokenStatus.InConsultation or TokenStatus.Completed }) return ServiceResult.Fail("The patient was already seen.");
        if (await _repo.HasVisitAsync(a.Id)) return ServiceResult.Fail("A visit record exists for this appointment.");

        if (a.Token is { Status: TokenStatus.Waiting } t) t.Status = TokenStatus.Skipped;
        a.Status = AppointmentStatus.NoShow;
        _repo.Add(new AppointmentChange
        {
            AppointmentId = a.Id, Kind = AppointmentChangeKind.NoShow, ChangedById = userId, ChangedByRole = role,
            FromDate = a.AppointmentDate, FromStart = a.StartTime, IsLate = true
        });
        try { await _repo.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ history + refund follow-up
    public async Task<AppointmentChangesViewModel> GetHistoryAsync(AppointmentChangeFilter f, string userId, string role)
    {
        f.DoctorId = role == Roles.Doctor ? userId : null;
        var list = await _repo.SearchAsync(f);
        return new AppointmentChangesViewModel
        {
            Role = role, Filter = f,
            Items = list.Select(c => new AppointmentChangeItem
            {
                Id = c.Id, At = ClinicTime.FromUtc(c.CreatedAt), Kind = c.Kind, ChangedByRole = c.ChangedByRole,
                PatientName = c.Appointment?.Patient?.FullName ?? "Patient", DoctorName = NameFormat.Doctor(c.Appointment?.Doctor?.FullName ?? "Doctor"),
                FromDate = c.FromDate, FromStart = c.FromStart, ToDate = c.ToDate, ToStart = c.ToStart, Reason = c.Reason,
                IsLate = c.IsLate, RefundDue = c.RefundDue, RefundHandledAt = c.RefundHandledAt
            }).ToList()
        };
    }

    public async Task<ServiceResult> MarkRefundHandledAsync(int changeId, string userId)
    {
        var c = await _repo.GetAsync(changeId, track: true);
        if (c is null || !c.RefundDue) return ServiceResult.Fail("Nothing to mark.");
        if (c.RefundHandledAt is not null) return ServiceResult.Ok();
        c.RefundHandledAt = ClinicTime.Now; c.RefundHandledById = userId;
        await _repo.SaveAsync();
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ helpers
    private static bool CanTouch(Appointment a, string userId, string role) =>
        role == Roles.Admin || (role == Roles.Patient && a.PatientId == userId) || (role == Roles.Doctor && a.DoctorId == userId);

    /// <summary>Rules that need the database: a visit already started, or the queue already moved on.</summary>
    private async Task<string?> BlockedAsync(Appointment a, string role, bool forCancel)
    {
        if (await _repo.HasVisitAsync(a.Id)) return "A visit record already exists for this appointment.";
        if (a.Token is { Status: TokenStatus.InConsultation or TokenStatus.Completed }) return "The patient is already in consultation.";
        if (a.Token is { Status: TokenStatus.Waiting } && role == Roles.Patient)
            return "You have already checked in. Please ask the front desk to " + (forCancel ? "cancel" : "move") + " this appointment.";
        return null;
    }

    private static string? MoneyNote(Invoice? invoice, bool late)
    {
        if (invoice is null) return null;
        if (invoice.Status == InvoiceStatus.Unpaid) return $"Invoice {invoice.InvoiceNumber} is unpaid and will be cancelled.";
        return late
            ? $"Invoice {invoice.InvoiceNumber} was paid. Because this is a late cancellation the fee is not refunded."
            : $"Invoice {invoice.InvoiceNumber} was paid. A refund will be arranged by the front desk.";
    }

    private string PolicyNote(string role) => role == Roles.Patient
        ? $"Free changes up to {_policy.FreeChangeHours} hours before the visit. Later changes need a reason and a paid fee is not refunded. Online changes close {_policy.MinNoticeHours} hour(s) before the visit. Rescheduling is allowed {_policy.MaxReschedules} time(s) per appointment."
        : $"Patient policy: free changes up to {_policy.FreeChangeHours} hours before the visit, no refund after that. Front desk and doctors can still change closer to the visit.";

    private static AppointmentSummary Summary(Appointment a) => new()
    {
        Id = a.Id, DoctorName = NameFormat.Doctor(a.Doctor?.FullName ?? "Doctor"), Specialty = a.Doctor?.Specialty,
        PatientName = a.Patient?.FullName ?? "Patient", Date = a.AppointmentDate, Start = a.StartTime, End = a.EndTime,
        Mode = a.Mode, Reason = a.Reason, RescheduleCount = a.RescheduleCount
    };

    private static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    /// <summary>E-mail the other side. Best effort: a failed e-mail never undoes the change.</summary>
    private async Task NotifyAsync(Appointment a, string actorRole, string what, string? reason, string oldWhen, string? newWhen)
    {
        var reasonHtml = string.IsNullOrWhiteSpace(reason) ? "" : $"<p>Reason: {WebUtility.HtmlEncode(reason)}</p>";
        var patient = WebUtility.HtmlEncode(a.Patient?.FullName ?? "Patient");
        var doctor = WebUtility.HtmlEncode(NameFormat.Doctor(a.Doctor?.FullName ?? "Doctor"));
        var body = $"<p>The appointment of {patient} with {doctor} on <strong>{oldWhen}</strong> has been <strong>{what}</strong>"
                   + (newWhen is null ? "." : $". The new time is <strong>{newWhen}</strong>.") + "</p>" + reasonHtml;

        if (actorRole != Roles.Patient) await _mail.TrySendAsync(a.Patient?.Email, $"Your appointment was {what}", body);
        if (actorRole == Roles.Patient) await _mail.TrySendAsync(a.Doctor?.Email, $"An appointment was {what}", body);
    }
}
