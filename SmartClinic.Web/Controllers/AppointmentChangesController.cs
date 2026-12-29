using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 4 #6: cancel and reschedule with policy rules, no-show, and the change history with refund follow-up.</summary>
[Authorize]
public class AppointmentChangesController : Controller
{
    private readonly IAppointmentChangeService _changes;
    public AppointmentChangesController(IAppointmentChangeService changes) => _changes = changes;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Admin) ? Roles.Admin : User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    // ---------------------------------------------------------------- cancel
    public async Task<IActionResult> Cancel(int id)
    {
        var (page, error) = await _changes.GetCancelPageAsync(id, UserId, Role);
        if (page is null) { TempData["Error"] = error; return RedirectToAction("Index", "Appointments"); }
        return View(page);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var r = await _changes.CancelAsync(id, reason, UserId, Role);
        if (r.Success) { TempData["Success"] = "Appointment cancelled."; return RedirectToAction("Index", "Appointments"); }
        TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Cancel), new { id });
    }

    // ---------------------------------------------------------------- reschedule (patient or admin)
    [Authorize(Roles = Roles.Patient + "," + Roles.Admin)]
    public async Task<IActionResult> Reschedule(int id)
    {
        var (page, error) = await _changes.GetReschedulePageAsync(id, UserId, Role);
        if (page is null) { TempData["Error"] = error; return RedirectToAction("Index", "Appointments"); }
        return View(page);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Patient + "," + Roles.Admin)]
    public async Task<IActionResult> Reschedule(int id, DateOnly? date, TimeOnly? start, string? reason)
    {
        if (date is null || start is null) { TempData["Error"] = "Choose a new date and time."; return RedirectToAction(nameof(Reschedule), new { id }); }
        var r = await _changes.RescheduleAsync(id, date.Value, start.Value, reason, UserId, Role);
        if (r.Success) { TempData["Success"] = $"Appointment moved to {date.Value.Pretty()} at {start.Value.Hm()}."; return RedirectToAction("Index", "Appointments"); }
        TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Reschedule), new { id });
    }

    // ---------------------------------------------------------------- no-show
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Doctor + "," + Roles.Admin)]
    public async Task<IActionResult> NoShow(int id)
    {
        var r = await _changes.MarkNoShowAsync(id, UserId, Role);
        if (r.Success) TempData["Success"] = "Marked as no-show."; else TempData["Error"] = r.Error;
        return RedirectToAction("Index", "Appointments", new { Scope = "all" });
    }

    // ---------------------------------------------------------------- history (admin: all, doctor: own)
    [Authorize(Roles = Roles.Doctor + "," + Roles.Admin)]
    public async Task<IActionResult> History([FromQuery] AppointmentChangeFilter filter) => View(await _changes.GetHistoryAsync(filter, UserId, Role));

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RefundHandled(int id)
    {
        var r = await _changes.MarkRefundHandledAsync(id, UserId);
        if (r.Success) TempData["Success"] = "Refund marked as handled."; else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(History), new { RefundPending = true });
    }
}
