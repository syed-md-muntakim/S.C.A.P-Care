using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Reporting;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 2 #6: report export (PDF / Excel) for invoices, appointments, queue, inventory, beds and more.</summary>
[Authorize]
public class ReportsController : Controller
{
    private readonly IReportExportService _reports;
    private readonly IAppointmentService _appts;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<ReportsController> _log;

    public ReportsController(IReportExportService reports, IAppointmentService appts, UserManager<ApplicationUser> users, ILogger<ReportsController> log)
    {
        _reports = reports; _appts = appts; _users = users; _log = log;
    }

    private string Role => User.IsInRole(Roles.Admin) ? Roles.Admin : User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    // The reports hub: every report the signed-in role may export, each with its own filters.
    public async Task<IActionResult> Index() => View(new ReportHubViewModel
    {
        Role = Role,
        Today = ClinicTime.Today.Iso(),
        Reports = _reports.ListFor(Role).ToList(),
        Doctors = Role == Roles.Admin ? await _appts.DoctorOptionsAsync() : new()
    });

    // GET /Reports/Download?key=invoices&format=pdf&From=...&To=...
    public async Task<IActionResult> Download(string key, string format, [FromQuery] ReportParams p)
    {
        if (!TryFormat(format, out var fmt)) { TempData["Error"] = "Choose PDF or Excel."; return RedirectToAction(nameof(Index)); }

        try
        {
            var user = await _users.GetUserAsync(User);
            var ctx = new ReportContext(User.FindFirstValue(ClaimTypes.NameIdentifier)!, Role, user?.FullName ?? User.Identity?.Name ?? "User");
            var file = await _reports.ExportAsync(key, fmt, p, ctx);

            Response.Headers["Cache-Control"] = "no-store";      // reports contain personal and financial data
            return File(file.Content, file.ContentType, file.FileName);
        }
        catch (ReportException ex) when (ex.Kind == ReportError.Forbidden) { return Forbid(); }
        catch (ReportException ex) when (ex.Kind == ReportError.NotFound) { return NotFound(); }
        catch (ReportException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Report export failed: {Key} {Format}", key, format);
            TempData["Error"] = "The file could not be generated. Please try again, or narrow the filters.";
            return RedirectToAction(nameof(Index));
        }
    }

    private static bool TryFormat(string? format, out ExportFormat fmt)
    {
        switch (format?.Trim().ToLowerInvariant())
        {
            case "pdf": fmt = ExportFormat.Pdf; return true;
            case "excel": case "xlsx": fmt = ExportFormat.Excel; return true;
            default: fmt = default; return false;
        }
    }
}
