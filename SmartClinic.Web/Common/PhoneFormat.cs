namespace SmartClinic.Web.Common;

public static class PhoneFormat
{
    /// <summary>"01711-000001" -> "+8801711000001". National numbers starting with 0 get the default country code.</summary>
    public static string? ToE164(string? raw, string defaultCountryCode = "+880")
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        var digits = new string(s.Where(char.IsDigit).ToArray());
        if (digits.Length < 7) return null;
        if (s.StartsWith('+')) return "+" + digits;
        if (digits.StartsWith("00")) return "+" + digits[2..];
        if (digits.StartsWith('0')) return defaultCountryCode + digits[1..];
        return defaultCountryCode + digits;
    }
}
