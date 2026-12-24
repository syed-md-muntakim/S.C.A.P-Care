using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace SmartClinic.Web.Services;

public class SmtpOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "Smart Clinic";
}

/// <summary>
/// Sprint 3 #13: real e-mail through SMTP. Used when Smtp:Enabled is true; otherwise ConsoleEmailSender logs the mail.
/// Port 465 = implicit SSL, any other port = STARTTLS. If the chosen port cannot be reached (some networks block 587 or 465),
/// the other Gmail port is tried once before giving up. Errors are turned into plain sentences that say what to fix.
/// </summary>
public class MailKitEmailSender : IAppEmailSender
{
    private readonly SmtpOptions _o;
    private readonly ILogger<MailKitEmailSender> _log;

    public MailKitEmailSender(IOptions<SmtpOptions> options, ILogger<MailKitEmailSender> log)
    {
        _o = options.Value; _log = log;
    }

    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        var user = _o.UserName?.Trim() ?? string.Empty;
        var password = (_o.Password ?? string.Empty).Replace(" ", "").Trim();      // Gmail shows App Passwords with spaces
        if (user.Length == 0 || password.Length == 0)
            throw new InvalidOperationException("SMTP is enabled but Smtp:UserName or Smtp:Password is empty. Set both with dotnet user-secrets.");
        if (string.IsNullOrWhiteSpace(_o.Host)) throw new InvalidOperationException("Smtp:Host is empty.");

        var from = string.IsNullOrWhiteSpace(_o.FromAddress) ? user : _o.FromAddress.Trim();
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_o.FromName, from));
        message.To.Add(MailboxAddress.Parse(to.Trim()));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        // ports to try: the configured one first, then (Gmail only) the other standard port
        var ports = new List<int> { _o.Port };
        if (_o.Host.Contains("gmail", StringComparison.OrdinalIgnoreCase)) ports.Add(_o.Port == 465 ? 587 : 465);

        Exception? last = null;
        foreach (var port in ports)
        {
            using var client = new SmtpClient { Timeout = 20000, CheckCertificateRevocation = false };   // revocation lookups fail behind many antivirus / campus networks
            try
            {
                var tls = port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
                await client.ConnectAsync(_o.Host.Trim(), port, tls);
                await client.AuthenticateAsync(user, password);
                await client.SendAsync(message);
                await client.DisconnectAsync(true);
                return;
            }
            catch (AuthenticationException ex)
            {
                // wrong login: another port will not help
                throw new InvalidOperationException(
                    "The mail server rejected the login. For Gmail use your full address as Smtp:UserName and a 16-character App Password (not your normal password; 2-Step Verification must be on).", ex);
            }
            catch (Exception ex) when (ex is SocketException or TimeoutException or OperationCanceledException or SslHandshakeException or IOException or ServiceNotConnectedException)
            {
                _log.LogWarning(ex, "SMTP {Host}:{Port} could not be reached", _o.Host, port);
                last = ex;
            }
        }
        throw new InvalidOperationException(
            $"Could not connect to {_o.Host} (tried port {string.Join(" and ", ports)}): {last?.Message} " +
            "Your network, firewall or antivirus may block outgoing SMTP. Try another network (for example a phone hotspot), or use an HTTPS-based provider.", last);
    }
}
