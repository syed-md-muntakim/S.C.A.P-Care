using SmartClinic.Web.Services;

namespace SmartClinic.Web.Services;

/// <summary>
/// Sprint 4: best-effort notification e-mail. A failed or skipped e-mail never fails the action it belongs to.
/// Demo/seed accounts (".local" addresses) are skipped.
/// </summary>
public interface INotificationMailer
{
    Task TrySendAsync(string? to, string subject, string htmlBody);
}

public class NotificationMailer : INotificationMailer
{
    private readonly IAppEmailSender _email;
    private readonly ILogger<NotificationMailer> _log;
    public NotificationMailer(IAppEmailSender email, ILogger<NotificationMailer> log) { _email = email; _log = log; }

    public async Task TrySendAsync(string? to, string subject, string htmlBody)
    {
        if (string.IsNullOrWhiteSpace(to) || to.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) return;
        try { await _email.SendAsync(to, subject, htmlBody); }
        catch (Exception ex) { _log.LogWarning(ex, "Notification e-mail to {To} could not be sent.", to); }
    }
}
