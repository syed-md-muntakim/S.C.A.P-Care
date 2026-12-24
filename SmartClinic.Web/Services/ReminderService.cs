using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface IReminderService
{
    Task<ReminderRunResult> ProcessDueAsync(CancellationToken ct = default);
    Task<ReminderIndexViewModel> GetIndexAsync(ReminderFilter filter);
    Task<ServiceResult> SendTestEmailAsync(string to);
}

/// <summary>
/// Sprint 3 #13. A built-in background worker calls ProcessDueAsync every minute:
///   Confirmation  - right after booking (only for appointments booked in the last 24 hours)
///   Reminder      - Reminders:LeadHours before the slot (default 24)
///   FinalReminder - Reminders:FinalLeadHours before the slot (default 2)
/// Each message goes by e-mail (SMTP) and, when enabled, by SMS. A NotificationLog row is inserted first, so a message is never sent twice.
/// </summary>
public class ReminderService : IReminderService
{
    private const int MaxAttempts = 3;
    private readonly IReminderRepository _repo;
    private readonly IAppEmailSender _email;
    private readonly ISmsSender _sms;
    private readonly IConfiguration _cfg;
    private readonly ILogger<ReminderService> _log;

    public ReminderService(IReminderRepository repo, IAppEmailSender email, ISmsSender sms, IConfiguration cfg, ILogger<ReminderService> log)
    {
        _repo = repo; _email = email; _sms = sms; _cfg = cfg; _log = log;
    }

    private int LeadHours => Math.Max(1, _cfg.GetValue<int?>("Reminders:LeadHours") ?? 24);
    private int FinalLeadHours => Math.Max(1, _cfg.GetValue<int?>("Reminders:FinalLeadHours") ?? 2);

    // ------------------------------------------------------------------ worker entry point
    public async Task<ReminderRunResult> ProcessDueAsync(CancellationToken ct = default)
    {
        var now = ClinicTime.Now;
        var window = Math.Max(LeadHours, FinalLeadHours);
        var candidates = await _repo.CandidatesAsync(ClinicTime.Today, DateOnly.FromDateTime(now.AddHours(window)), DateTime.UtcNow.AddHours(-24), 500);
        if (candidates.Count == 0) return new ReminderRunResult(0, 0);

        var logs = (await _repo.ForAppointmentsAsync(candidates.Select(c => c.Id)))
            .ToDictionary(n => (n.AppointmentId, n.Kind, n.Channel));

        int sent = 0, failed = 0;
        foreach (var a in candidates)
        {
            if (ct.IsCancellationRequested) break;
            var start = a.AppointmentDate.ToDateTime(a.StartTime);
            if (start <= now) continue;

            var untilStart = start - now;
            var created = ClinicTime.FromUtc(a.CreatedAt);      // booking time in clinic time
            var kinds = new List<NotificationKind>();
            if (DateTime.UtcNow - a.CreatedAt <= TimeSpan.FromHours(24)) kinds.Add(NotificationKind.Confirmation);
            // Reminders only when the booking was made before the reminder window opened (no spam for last-minute bookings).
            if (untilStart <= TimeSpan.FromHours(LeadHours) && created < start.AddHours(-LeadHours)) kinds.Add(NotificationKind.Reminder);
            if (untilStart <= TimeSpan.FromHours(FinalLeadHours) && created < start.AddHours(-FinalLeadHours)) kinds.Add(NotificationKind.FinalReminder);

            foreach (var kind in kinds)
            {
                var msg = ReminderMessages.Build(kind, a);

                var emailTo = a.Patient?.Email;
                if (!string.IsNullOrWhiteSpace(emailTo))
                {
                    var r = await DeliverAsync(a.Id, kind, NotificationChannel.Email, emailTo, logs, () => _email.SendAsync(emailTo, msg.Subject, msg.Html));
                    if (r is true) sent++; else if (r is false) failed++;
                }

                var phone = a.Patient?.PhoneNumber;
                if (_sms.IsEnabled && !string.IsNullOrWhiteSpace(phone))
                {
                    var r = await DeliverAsync(a.Id, kind, NotificationChannel.Sms, phone, logs, () => _sms.SendAsync(phone, msg.Sms));
                    if (r is true) sent++; else if (r is false) failed++;
                }
            }
        }
        if (sent + failed > 0) _log.LogInformation("Reminders: {Sent} sent, {Failed} failed", sent, failed);
        return new ReminderRunResult(sent, failed);
    }

    /// <summary>Returns true = sent, false = failed, null = nothing to do (already sent, retry not due, or claimed by another instance).</summary>
    private async Task<bool?> DeliverAsync(int appointmentId, NotificationKind kind, NotificationChannel channel, string recipient,
        Dictionary<(int, NotificationKind, NotificationChannel), NotificationLog> logs, Func<Task> send)
    {
        logs.TryGetValue((appointmentId, kind, channel), out var log);

        if (log is null)
        {   // claim the message first: the unique index stops any other worker from sending the same one
            log = new NotificationLog { AppointmentId = appointmentId, Kind = kind, Channel = channel, Recipient = Trim(recipient, 256) };
            _repo.Add(log);
            try { await _repo.SaveAsync(); }
            catch (DbUpdateException) { _repo.Detach(log); return null; }
            logs[(appointmentId, kind, channel)] = log;
        }
        else
        {
            if (log.Status == NotificationStatus.Sent) return null;
            var lastTry = log.UpdatedAt ?? log.CreatedAt;
            if (log.Status == NotificationStatus.Failed)
            {
                if (log.Attempts >= MaxAttempts) return null;
                if (DateTime.UtcNow - lastTry < TimeSpan.FromMinutes(5 * Math.Max(1, log.Attempts))) return null;   // back off between retries
            }
            else if (DateTime.UtcNow - lastTry < TimeSpan.FromMinutes(10)) return null;                          // still being sent elsewhere
        }

        log.Attempts++;
        try
        {
            await send();
            log.Status = NotificationStatus.Sent; log.SentAt = DateTime.UtcNow; log.Error = null;
        }
        catch (Exception ex)
        {
            log.Status = NotificationStatus.Failed; log.Error = Trim(ex.Message, 300);
            _log.LogWarning(ex, "{Channel} {Kind} for appointment {Id} failed", channel, kind, appointmentId);
        }

        try { await _repo.SaveAsync(); }
        catch (DbUpdateException ex) { _log.LogError(ex, "Could not save the notification log for appointment {Id}", appointmentId); }
        return log.Status == NotificationStatus.Sent;
    }

    // ------------------------------------------------------------------ admin page
    public async Task<ReminderIndexViewModel> GetIndexAsync(ReminderFilter f)
    {
        var rows = await _repo.SearchAsync(f);
        return new ReminderIndexViewModel
        {
            Filter = f,
            Summary = await _repo.SummaryAsync(DateTime.UtcNow.AddHours(-24)),
            EmailLive = _cfg.GetValue<bool>("Smtp:Enabled"),
            SmsProvider = _cfg["Sms:Provider"] ?? "Console",
            Items = rows.Select(n => new ReminderLogItem
            {
                Id = n.Id, CreatedAt = n.CreatedAt, Channel = n.Channel, Kind = n.Kind, Status = n.Status,
                Recipient = n.Recipient, Attempts = n.Attempts, Error = n.Error,
                PatientName = n.Appointment?.Patient?.FullName ?? "Patient",
                AppointmentText = n.Appointment is null ? "" : $"{n.Appointment.AppointmentDate.Pretty()} {n.Appointment.StartTime.Hm()}"
            }).ToList()
        };
    }

    public async Task<ServiceResult> SendTestEmailAsync(string to)
    {
        if (string.IsNullOrWhiteSpace(to)) return ServiceResult.Fail("Enter an e-mail address to send the test to.");
        try
        {
            await _email.SendAsync(to, "Smart Clinic test e-mail", "<p>This is a test e-mail from Smart Clinic. Your SMTP settings work.</p>");
            return ServiceResult.Ok();
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Test e-mail failed");
            return ServiceResult.Fail("The e-mail could not be sent: " + Trim(ex.Message, 500));
        }
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];
}

/// <summary>Runs ReminderService every minute. This replaces Hangfire: no extra package, no extra database tables.</summary>
public class ReminderWorker : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly IConfiguration _cfg;
    private readonly ILogger<ReminderWorker> _log;

    public ReminderWorker(IServiceProvider sp, IConfiguration cfg, ILogger<ReminderWorker> log)
    {
        _sp = sp; _cfg = cfg; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_cfg.GetValue<bool?>("Reminders:Enabled") == false) { _log.LogInformation("Reminder worker is switched off (Reminders:Enabled = false)."); return; }

        var seconds = Math.Max(15, _cfg.GetValue<int?>("Reminders:PollSeconds") ?? 60);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);      // let startup, migrations and seeding finish
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
            do
            {
                try
                {
                    using var scope = _sp.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IReminderService>().ProcessDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogError(ex, "Reminder run failed");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { /* application is stopping */ }
    }
}
