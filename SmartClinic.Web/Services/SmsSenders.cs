using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SmartClinic.Web.Common;

namespace SmartClinic.Web.Services;

public class SmsOptions
{
    /// <summary>Off | Console | Twilio</summary>
    public string Provider { get; set; } = "Console";
    public string AccountSid { get; set; } = string.Empty;
    public string AuthToken { get; set; } = string.Empty;
    public string FromNumber { get; set; } = string.Empty;
    public string DefaultCountryCode { get; set; } = "+880";
}

public interface ISmsSender
{
    bool IsEnabled { get; }
    Task SendAsync(string to, string message);
}

/// <summary>Sms:Provider = Off. Reminders are e-mail only.</summary>
public class DisabledSmsSender : ISmsSender
{
    public bool IsEnabled => false;
    public Task SendAsync(string to, string message) => Task.CompletedTask;
}

/// <summary>Dev stub (Sms:Provider = Console): writes the SMS to the application log.</summary>
public class ConsoleSmsSender : ISmsSender
{
    private readonly ILogger<ConsoleSmsSender> _log;
    public ConsoleSmsSender(ILogger<ConsoleSmsSender> log) => _log = log;

    public bool IsEnabled => true;

    public Task SendAsync(string to, string message)
    {
        _log.LogInformation("SMS to {To}: {Message}", to, message);
        return Task.CompletedTask;
    }
}

/// <summary>Sms:Provider = Twilio. Plain REST call, no extra package. A trial account can only text verified numbers.</summary>
public class TwilioSmsSender : ISmsSender
{
    private readonly HttpClient _http;
    private readonly SmsOptions _o;

    public TwilioSmsSender(HttpClient http, IOptions<SmsOptions> options)
    {
        _http = http; _o = options.Value;
    }

    public bool IsEnabled => true;

    public async Task SendAsync(string to, string message)
    {
        if (string.IsNullOrWhiteSpace(_o.AccountSid) || string.IsNullOrWhiteSpace(_o.AuthToken) || string.IsNullOrWhiteSpace(_o.FromNumber))
            throw new InvalidOperationException("Twilio is selected but Sms:AccountSid / Sms:AuthToken / Sms:FromNumber are not set.");

        var number = PhoneFormat.ToE164(to, _o.DefaultCountryCode)
                     ?? throw new InvalidOperationException("The phone number is not valid.");

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{_o.AccountSid}/Messages.json")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = number, ["From"] = _o.FromNumber, ["Body"] = message
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_o.AccountSid}:{_o.AuthToken}")));

        using var response = await _http.SendAsync(request);
        if (response.IsSuccessStatusCode) return;

        var body = await response.Content.ReadAsStringAsync();
        throw new InvalidOperationException("Twilio: " + ExtractMessage(body));
    }

    private static string ExtractMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var m) && m.GetString() is { } text) return text;
        }
        catch (JsonException) { }
        return body.Length > 200 ? body[..200] : body;
    }
}
