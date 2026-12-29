using System.Globalization;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface IAnalyticsService
{
    static readonly int[] Ranges = { 7, 30, 90, 365 };
    Task<AnalyticsViewModel> BuildAsync(int days, string userId, string role);
    Task<AnalyticsViewModel> BuildAsync(DateOnly from, DateOnly to, string userId, string role);
}

/// <summary>
/// Sprint 4 #18. Admin sees the whole clinic; a doctor sees only their own work (no clinic revenue).
/// Numbers are counted in memory from small projections, so the page does not depend on how EF translates grouping.
/// </summary>
public class AnalyticsService : IAnalyticsService
{
    private static readonly string Brand = "#5b21b6";
    private static readonly string[] Palette = { "#5b21b6", "#a78bfa", "#0ea5e9", "#f59e0b", "#10b981", "#ef4444", "#64748b" };

    private readonly IAnalyticsRepository _repo;
    public AnalyticsService(IAnalyticsRepository repo) => _repo = repo;

    public Task<AnalyticsViewModel> BuildAsync(int days, string userId, string role)
    {
        if (!IAnalyticsService.Ranges.Contains(days)) days = 30;
        var to = ClinicTime.Today;
        return BuildAsync(to.AddDays(-(days - 1)), to, userId, role);
    }

    public async Task<AnalyticsViewModel> BuildAsync(DateOnly from, DateOnly to, string userId, string role)
    {
        if (to < from) (from, to) = (to, from);
        if (to.DayNumber - from.DayNumber > 730) from = to.AddDays(-730);
        var isAdmin = role == Roles.Admin;
        var scope = isAdmin ? null : userId;                    // a doctor only ever sees their own numbers
        var span = to.DayNumber - from.DayNumber + 1;
        var bucket = span <= 31 ? "day" : span <= 120 ? "week" : "month";

        var appts = await _repo.AppointmentsAsync(from, to, scope);
        var ratings = await _repo.RatingsAsync(from, to, scope);
        var labCount = await _repo.LabOrderCountAsync(from, to, scope);
        var rxCount = await _repo.PrescriptionCountAsync(from, to, scope);
        var paid = isAdmin ? await _repo.PaidInvoicesAsync(from, to, null) : new List<AnPaidRow>();

        var vm = new AnalyticsViewModel { Role = role, Days = span, From = from, To = to, Bucket = bucket };

        // ---------------------------------------------------------------- KPIs
        var total = appts.Count;
        int Count(AppointmentStatus s) => appts.Count(a => a.Status == s);
        string Pct(int n) => total == 0 ? "-" : $"{n * 100.0 / total:0.#}%";
        vm.Kpis.Add(new AnKpi { Label = "Appointments", Value = total.ToString(CultureInfo.InvariantCulture) });
        vm.Kpis.Add(new AnKpi { Label = "Completed", Value = Pct(Count(AppointmentStatus.Completed)), Hint = Count(AppointmentStatus.Completed) + " visits" });
        vm.Kpis.Add(new AnKpi { Label = "Cancelled", Value = Pct(Count(AppointmentStatus.Cancelled)), Hint = Count(AppointmentStatus.Cancelled) + " appointments" });
        vm.Kpis.Add(new AnKpi { Label = "No-show", Value = Pct(Count(AppointmentStatus.NoShow)), Hint = Count(AppointmentStatus.NoShow) + " appointments" });
        if (isAdmin)
        {
            vm.Kpis.Add(new AnKpi { Label = "New patients", Value = (await _repo.NewPatientsAsync(from, to)).ToString(CultureInfo.InvariantCulture) });
            vm.Kpis.Add(new AnKpi { Label = "Revenue (paid)", Value = paid.Sum(p => p.Amount).Money() });
            vm.Kpis.Add(new AnKpi { Label = "Outstanding", Value = (await _repo.OutstandingAsync(null)).Money(), Hint = "unpaid invoices, all time" });
        }
        vm.Kpis.Add(new AnKpi { Label = "Lab orders", Value = labCount.ToString(CultureInfo.InvariantCulture) });
        vm.Kpis.Add(new AnKpi { Label = "Prescriptions", Value = rxCount.ToString(CultureInfo.InvariantCulture) });
        vm.Kpis.Add(new AnKpi
        {
            Label = "Average rating",
            Value = ratings.Count == 0 ? "-" : ratings.Average(r => r.Rating).ToString("0.0", CultureInfo.InvariantCulture) + " / 5",
            Hint = ratings.Count + " review(s)"
        });

        // ---------------------------------------------------------------- charts
        var keys = BucketKeys(from, to, bucket);
        var labels = keys.Select(k => BucketLabel(k, bucket)).ToArray();
        decimal[] PerBucket(IEnumerable<DateOnly> dates)
        {
            var map = dates.GroupBy(d => BucketOf(d, bucket)).ToDictionary(g => g.Key, g => g.Count());
            return keys.Select(k => (decimal)(map.TryGetValue(k, out var n) ? n : 0)).ToArray();
        }

        var perStatus = new AnChart { Id = "byDay", Title = "Appointments over time", Stacked = true, Labels = labels };
        foreach (var (status, color) in new[]
                 {
                     (AppointmentStatus.Completed, "#10b981"), (AppointmentStatus.Booked, Brand),
                     (AppointmentStatus.Cancelled, "#94a3b8"), (AppointmentStatus.NoShow, "#f59e0b")
                 })
            perStatus.Series.Add(new AnSeries { Name = status.ToString(), Color = color, Values = PerBucket(appts.Where(a => a.Status == status).Select(a => a.Date)) });
        vm.Charts.Add(perStatus);

        vm.Charts.Add(Doughnut("status", "Appointment status", Enum.GetValues<AppointmentStatus>().Select(s => (s.ToString(), (decimal)Count(s))).ToList(),
            new[] { Brand, "#10b981", "#94a3b8", "#f59e0b" }));

        if (isAdmin)
        {
            var rev = paid.GroupBy(p => BucketOf(DateOnly.FromDateTime(p.PaidAt), bucket)).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
            vm.Charts.Add(new AnChart
            {
                Id = "revenue", Title = "Revenue (paid invoices)", Money = true, Labels = labels,
                Series = { new AnSeries { Name = "Revenue", Color = Brand, Values = keys.Select(k => rev.TryGetValue(k, out var v) ? v : 0m).ToArray() } }
            });
        }

        var hours = appts.Where(a => a.Status != AppointmentStatus.Cancelled).GroupBy(a => a.Start.Hour).OrderBy(g => g.Key).ToList();
        vm.Charts.Add(new AnChart
        {
            Id = "hours", Title = "Busiest hours", Labels = hours.Select(g => $"{g.Key:00}:00").ToArray(),
            Series = { new AnSeries { Name = "Appointments", Color = "#a78bfa", Values = hours.Select(g => (decimal)g.Count()).ToArray() } }
        });

        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
        vm.Charts.Add(new AnChart
        {
            Id = "weekday", Title = "By weekday", Labels = weekdays.Select(d => d.ToString()[..3]).ToArray(),
            Series = { new AnSeries { Name = "Appointments", Color = "#0ea5e9", Values = weekdays.Select(d => (decimal)appts.Count(a => a.Status != AppointmentStatus.Cancelled && a.Date.DayOfWeek == d)).ToArray() } }
        });

        vm.Charts.Add(Doughnut("mode", "In person and video", new List<(string, decimal)>
        {
            ("In person", appts.Count(a => a.Mode == ConsultationMode.InPerson && a.Status != AppointmentStatus.Cancelled)),
            ("Video", appts.Count(a => a.Mode == ConsultationMode.Video && a.Status != AppointmentStatus.Cancelled))
        }, new[] { Brand, "#0ea5e9" }));

        vm.Charts.Add(new AnChart
        {
            Id = "ratings", Title = "Ratings", Labels = new[] { "1 star", "2 stars", "3 stars", "4 stars", "5 stars" },
            Series = { new AnSeries { Name = "Reviews", Color = "#f59e0b", Values = Enumerable.Range(1, 5).Select(n => (decimal)ratings.Count(r => r.Rating == n)).ToArray() } }
        });

        if (isAdmin)
        {
            var methods = paid.GroupBy(p => string.IsNullOrWhiteSpace(p.Method) ? "Other" : p.Method!).OrderByDescending(g => g.Sum(p => p.Amount)).ToList();
            vm.PaymentMethods = methods.Select(g => new AnCountRow { Name = g.Key, Count = g.Count() }).ToList();
            vm.Charts.Add(Doughnut("methods", "Payment methods (amount)", methods.Select(g => (g.Key, g.Sum(p => p.Amount))).ToList(), Palette, money: true));
        }

        // ---------------------------------------------------------------- tables
        if (isAdmin)
        {
            var ids = appts.Select(a => a.DoctorId).Concat(ratings.Select(r => r.DoctorId)).Concat(paid.Where(p => p.DoctorId != null).Select(p => p.DoctorId!)).Distinct().ToList();
            var names = await _repo.DoctorsAsync(ids);
            vm.Doctors = ids.Select(id =>
            {
                var rs = ratings.Where(r => r.DoctorId == id).ToList();
                var mine = appts.Where(a => a.DoctorId == id).ToList();
                names.TryGetValue(id, out var info);
                return new AnDoctorRow
                {
                    Name = NameFormat.Doctor(info.Name ?? "Doctor"), Specialty = info.Specialty, Appointments = mine.Count,
                    Completed = mine.Count(a => a.Status == AppointmentStatus.Completed),
                    Rating = rs.Count == 0 ? null : rs.Average(r => r.Rating), RatingCount = rs.Count,
                    Revenue = paid.Where(p => p.DoctorId == id).Sum(p => p.Amount)
                };
            }).OrderByDescending(d => d.Appointments).ThenBy(d => d.Name).Take(15).ToList();
        }

        vm.Diagnoses = Top((await _repo.DiagnosesAsync(from, to, scope)).Select(d => d.Trim()), 8);
        vm.LabTests = Top(await _repo.LabTestNamesAsync(from, to, scope), 8);
        return vm;
    }

    // ------------------------------------------------------------------ helpers
    private static AnChart Doughnut(string id, string title, List<(string Name, decimal Value)> parts, string[] colors, bool money = false) => new()
    {
        Id = id, Title = title, Type = "doughnut", Money = money, Labels = parts.Select(p => p.Name).ToArray(), Colors = colors,
        Series = { new AnSeries { Name = title, Values = parts.Select(p => p.Value).ToArray() } }
    };

    private static List<AnCountRow> Top(IEnumerable<string> items, int take) =>
        items.Where(s => !string.IsNullOrWhiteSpace(s))
            .GroupBy(s => s.Trim().ToLowerInvariant())
            .Select(g => new AnCountRow { Name = g.First().Trim(), Count = g.Count() })
            .OrderByDescending(r => r.Count).ThenBy(r => r.Name).Take(take).ToList();

    private static DateOnly BucketOf(DateOnly d, string bucket) => bucket switch
    {
        "week" => d.AddDays(-(((int)d.DayOfWeek + 6) % 7)),      // Monday of that week
        "month" => new DateOnly(d.Year, d.Month, 1),
        _ => d
    };

    private static List<DateOnly> BucketKeys(DateOnly from, DateOnly to, string bucket)
    {
        var keys = new List<DateOnly>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var k = BucketOf(d, bucket);
            if (keys.Count == 0 || keys[^1] != k) keys.Add(k);
        }
        return keys;
    }

    private static string BucketLabel(DateOnly k, string bucket) =>
        bucket == "month" ? k.ToString("MMM yyyy", CultureInfo.InvariantCulture) : k.ToString("dd MMM", CultureInfo.InvariantCulture);
}
