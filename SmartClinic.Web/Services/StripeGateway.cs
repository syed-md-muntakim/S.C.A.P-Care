using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartClinic.Web.Services;

public sealed record StripeCheckoutRequest(int PaymentId, string ProductName, string Description, string Currency, long UnitAmountMinor,
                                           string? CustomerEmail, string SuccessUrl, string CancelUrl);

public sealed record StripeSessionInfo(string Id, string? Url, string PaymentStatus, string Status, string? PaymentIntentId, string? CardBrand, string? CardLast4);

public sealed record StripeWebhookEvent(string Type, string? ObjectId);

public sealed class PaymentGatewayException : Exception
{
    public PaymentGatewayException(string message) : base(message) { }
}

public interface IStripeGateway
{
    bool IsConfigured { get; }
    /// <summary>Why Stripe cannot be used right now (null when it is ready).</summary>
    string? ConfigProblem { get; }
    Task<StripeSessionInfo> CreateCheckoutSessionAsync(StripeCheckoutRequest request, CancellationToken ct = default);
    Task<StripeSessionInfo> GetSessionAsync(string sessionId, CancellationToken ct = default);
    StripeWebhookEvent? VerifyWebhook(string payload, string? signatureHeader);
}

/// <summary>
/// Stripe Checkout (test mode) over plain REST: no extra package. The secret key comes from Stripe:SecretKey (user secrets or an
/// environment variable, never from source control). Test card: 4242 4242 4242 4242, any future date, any CVC.
/// </summary>
public class StripeGateway : IStripeGateway
{
    private readonly HttpClient _http;
    private readonly IConfiguration _cfg;

    public StripeGateway(HttpClient http, IConfiguration cfg)
    {
        _http = http; _cfg = cfg;
    }

    private string? SecretKey => _cfg["Stripe:SecretKey"]?.Trim().Trim('"', '\'');

    public string? ConfigProblem =>
        string.IsNullOrWhiteSpace(SecretKey) ? "Stripe:SecretKey is empty. Set it with: dotnet user-secrets set \"Stripe:SecretKey\" \"sk_test_...\" (run inside the SmartClinic.Web folder, and start the app in the Development environment)."
        : SecretKey!.StartsWith("pk_", StringComparison.Ordinal) ? "Stripe:SecretKey holds a PUBLISHABLE key (pk_...). Use the SECRET key (sk_test_...) from Stripe Dashboard > Developers > API keys."
        : !(SecretKey.StartsWith("sk_", StringComparison.Ordinal) || SecretKey.StartsWith("rk_", StringComparison.Ordinal)) ? "Stripe:SecretKey is not a Stripe secret key (it must start with sk_test_)."
        : null;

    public bool IsConfigured => ConfigProblem is null;

    public async Task<StripeSessionInfo> CreateCheckoutSessionAsync(StripeCheckoutRequest r, CancellationToken ct = default)
    {
        var form = new List<KeyValuePair<string, string>>
        {
            new("mode", "payment"),
            new("success_url", r.SuccessUrl),
            new("cancel_url", r.CancelUrl),
            new("client_reference_id", r.PaymentId.ToString(CultureInfo.InvariantCulture)),
            new("metadata[payment_id]", r.PaymentId.ToString(CultureInfo.InvariantCulture)),
            new("payment_intent_data[description]", r.Description),
            new("line_items[0][quantity]", "1"),
            new("line_items[0][price_data][currency]", r.Currency),
            new("line_items[0][price_data][unit_amount]", r.UnitAmountMinor.ToString(CultureInfo.InvariantCulture)),
            new("line_items[0][price_data][product_data][name]", r.ProductName)
        };
        if (!string.IsNullOrWhiteSpace(r.CustomerEmail)) form.Add(new("customer_email", r.CustomerEmail));

        using var request = NewRequest(HttpMethod.Post, "v1/checkout/sessions");
        request.Content = new FormUrlEncodedContent(form);
        request.Headers.Add("Idempotency-Key", $"scap-{r.PaymentId}-{Guid.NewGuid():N}");   // unique per call: a reset database must not reuse an old key
        return await SendAsync(request, ct);
    }

    public async Task<StripeSessionInfo> GetSessionAsync(string sessionId, CancellationToken ct = default)
    {
        using var request = NewRequest(HttpMethod.Get, $"v1/checkout/sessions/{Uri.EscapeDataString(sessionId)}?expand%5B%5D=payment_intent.latest_charge");
        return await SendAsync(request, ct);
    }

    private HttpRequestMessage NewRequest(HttpMethod method, string path)
    {
        if (!IsConfigured) throw new PaymentGatewayException(ConfigProblem ?? "Stripe is not configured.");
        var request = new HttpRequestMessage(method, "https://api.stripe.com/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SecretKey);
        return request;
    }

    private async Task<StripeSessionInfo> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (!response.IsSuccessStatusCode)
            {
                var message = root.TryGetProperty("error", out var err) ? Str(err, "message") : null;
                throw new PaymentGatewayException(message ?? $"Stripe returned HTTP {(int)response.StatusCode}.");
            }
            return ParseSession(root);
        }
        catch (JsonException)
        {
            throw new PaymentGatewayException($"Stripe returned an unreadable answer (HTTP {(int)response.StatusCode}).");
        }
    }

    private static StripeSessionInfo ParseSession(JsonElement s)
    {
        string? intentId = null, brand = null, last4 = null;
        if (s.TryGetProperty("payment_intent", out var pi))
        {
            if (pi.ValueKind == JsonValueKind.String) intentId = pi.GetString();
            else if (pi.ValueKind == JsonValueKind.Object)
            {
                intentId = Str(pi, "id");
                if (pi.TryGetProperty("latest_charge", out var charge) && charge.ValueKind == JsonValueKind.Object
                    && charge.TryGetProperty("payment_method_details", out var details) && details.ValueKind == JsonValueKind.Object
                    && details.TryGetProperty("card", out var card) && card.ValueKind == JsonValueKind.Object)
                {
                    brand = Str(card, "brand"); last4 = Str(card, "last4");
                }
            }
        }
        return new StripeSessionInfo(Str(s, "id") ?? string.Empty, Str(s, "url"), Str(s, "payment_status") ?? string.Empty,
                                     Str(s, "status") ?? string.Empty, intentId, brand, last4);
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    // ------------------------------------------------------------------ webhook (Stripe-Signature: t=...,v1=...)
    public StripeWebhookEvent? VerifyWebhook(string payload, string? signatureHeader)
    {
        var secret = _cfg["Stripe:WebhookSecret"]?.Trim();
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(signatureHeader)) return null;

        string? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in signatureHeader.Split(','))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0].Trim() == "t") timestamp = kv[1].Trim();
            else if (kv[0].Trim() == "v1") signatures.Add(kv[1].Trim());
        }
        if (timestamp is null || signatures.Count == 0 || !long.TryParse(timestamp, out var ts)) return null;
        if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts) > 300) return null;     // replay protection

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{payload}"))).ToLowerInvariant();
        var valid = signatures.Any(sig => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sig), Encoding.UTF8.GetBytes(expected)));
        if (!valid) return null;

        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            var type = Str(root, "type") ?? string.Empty;
            string? objectId = null;
            if (root.TryGetProperty("data", out var data) && data.TryGetProperty("object", out var obj)) objectId = Str(obj, "id");
            return new StripeWebhookEvent(type, objectId);
        }
        catch (JsonException) { return null; }
    }
}
