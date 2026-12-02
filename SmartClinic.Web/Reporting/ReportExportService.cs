using System.Text.RegularExpressions;
using SmartClinic.Web.Common;

namespace SmartClinic.Web.Reporting;

public class ReportExportService : IReportExportService
{
    private readonly Dictionary<string, IReportProvider> _providers;
    private readonly Dictionary<ExportFormat, IReportRenderer> _renderers;
    private readonly ILogger<ReportExportService> _log;

    public ReportExportService(IEnumerable<IReportProvider> providers, IEnumerable<IReportRenderer> renderers, ILogger<ReportExportService> log)
    {
        _providers = providers.ToDictionary(p => p.Definition.Key, StringComparer.OrdinalIgnoreCase);
        _renderers = renderers.ToDictionary(r => r.Format);
        _log = log;
    }

    public IReadOnlyList<ReportDefinition> ListFor(string role) =>
        _providers.Values.Select(p => p.Definition)
            .Where(d => d.ListedOnHub && d.Roles.Contains(role))
            .OrderBy(d => d.Order).ThenBy(d => d.Title).ToList();

    public async Task<ReportFile> ExportAsync(string key, ExportFormat format, ReportParams p, ReportContext ctx)
    {
        if (!_providers.TryGetValue(key ?? string.Empty, out var provider))
            throw new ReportException(ReportError.NotFound, "Unknown report.");
        if (!provider.Definition.Roles.Contains(ctx.Role))
            throw new ReportException(ReportError.Forbidden, "You do not have access to this report.");

        var doc = await provider.BuildAsync(p, ctx);
        doc.GeneratedBy = ctx.DisplayName;
        doc.GeneratedAt = ClinicTime.Now;

        var file = Render(doc, format);
        _log.LogInformation("Report exported: {Report} as {Format} by {User} ({Role})", key, format, ctx.UserId, ctx.Role);
        return file;
    }

    public ReportFile Render(ReportDocument document, ExportFormat format)
    {
        if (document.GeneratedAt == default) document.GeneratedAt = ClinicTime.Now;
        var renderer = _renderers[format];
        var name = Regex.Replace(document.FileName, @"[^A-Za-z0-9._-]+", "-").Trim('-');
        if (name.Length == 0) name = "report";
        return new ReportFile(renderer.Render(document), renderer.ContentType, $"{name}-{document.GeneratedAt:yyyyMMdd-HHmm}{renderer.Extension}");
    }
}
