using System.Globalization;

namespace SmartClinic.Web.Common;

/// The clinic works in Bangladesh time, but cloud servers usually run in UTC.
/// Always use ClinicTime.Today / ClinicTime.Now instead of DateTime.Today / DateTime.Now.

public static class ClinicTime
{
    private static readonly TimeZoneInfo Zone = Resolve();

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "Asia/Dhaka", "Bangladesh Standard Time" }) // Linux id, Windows id
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Local;
    }

    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);

    /// <summary>Converts a stored UTC time (CreatedAt, UpdatedAt) to clinic time for display.</summary>
    public static DateTime FromUtc(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
    /// <summary>Converts a clinic-time value (such as the start of a clinic day) to UTC, to compare with CreatedAt/UpdatedAt.</summary>
    public static DateTime ToUtc(DateTime clinic) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(clinic, DateTimeKind.Unspecified), Zone);
    public static DateOnly Today => DateOnly.FromDateTime(Now);
    public static TimeOnly TimeNow => TimeOnly.FromDateTime(Now);
}

/// <summary>Culture-safe formatting helpers (so ":" and "-" never change with server culture).</summary>
public static class DateTimeFormatExtensions
{
    public static string Hm(this TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
    public static string Iso(this DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Pretty(this DateOnly d) => d.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
}
