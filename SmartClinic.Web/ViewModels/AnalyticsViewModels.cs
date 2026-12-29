namespace SmartClinic.Web.ViewModels;

public class AnSeries
{
    public string Name { get; set; } = string.Empty;
    public decimal[] Values { get; set; } = Array.Empty<decimal>();
    public string? Color { get; set; }
}

/// <summary>One chart. The page serialises it to JSON for analytics.js.</summary>
public class AnChart
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Type { get; set; } = "bar";            // bar | doughnut
    public bool Stacked { get; set; }
    public bool Money { get; set; }
    public string[] Labels { get; set; } = Array.Empty<string>();
    public string[]? Colors { get; set; }                  // doughnut slice colours
    public List<AnSeries> Series { get; set; } = new();
    public bool IsEmpty => Series.All(s => s.Values.All(v => v == 0));
}

public class AnKpi
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Hint { get; set; }
}

public class AnDoctorRow
{
    public string Name { get; set; } = string.Empty;
    public string? Specialty { get; set; }
    public int Appointments { get; set; }
    public int Completed { get; set; }
    public double? Rating { get; set; }
    public int RatingCount { get; set; }
    public decimal Revenue { get; set; }
}

public class AnCountRow
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class AnalyticsViewModel
{
    public string Role { get; set; } = string.Empty;
    public int Days { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string Bucket { get; set; } = "day";
    public List<AnKpi> Kpis { get; set; } = new();
    public List<AnChart> Charts { get; set; } = new();
    public List<AnDoctorRow> Doctors { get; set; } = new();
    public List<AnCountRow> Diagnoses { get; set; } = new();
    public List<AnCountRow> LabTests { get; set; } = new();
    public List<AnCountRow> PaymentMethods { get; set; } = new();
}
