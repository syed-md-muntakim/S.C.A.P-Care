using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 3 #5: EMR with visit history. Doctors write and read records; patients read their own finalized visits.</summary>
[Authorize(Roles = Roles.Doctor + "," + Roles.Patient)]
public class EmrController : Controller
{
    private readonly IEmrService _emr;
    public EmrController(IEmrService emr) => _emr = emr;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    // Doctor: find a patient. Patient: straight to their own history.
    public async Task<IActionResult> Index(string? q)
    {
        if (Role == Roles.Patient) return RedirectToAction(nameof(History));
        return View(await _emr.SearchPatientsAsync(q));
    }

    public async Task<IActionResult> History(string? patientId, [FromQuery] VisitHistoryFilter filter)
    {
        var vm = await _emr.GetHistoryAsync(patientId, filter, UserId, Role);
        return vm is null ? NotFound() : View(vm);
    }

    public async Task<IActionResult> Details(int id)
    {
        var vm = await _emr.GetDetailsAsync(id, UserId, Role);
        return vm is null ? NotFound() : View(vm);
    }

    // ---------------------------------------------------------------- doctor: write the record
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Open(int appointmentId)
    {
        var (result, visitId) = await _emr.OpenForAppointmentAsync(appointmentId, UserId);
        if (!result.Success || visitId is null)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction("Index", "Appointments");
        }
        var details = await _emr.GetDetailsAsync(visitId.Value, UserId, Role);
        return details is { CanEdit: true } ? RedirectToAction(nameof(Edit), new { id = visitId }) : RedirectToAction(nameof(Details), new { id = visitId });
    }

    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Edit(int id)
    {
        var form = await _emr.GetEditFormAsync(id, UserId);
        if (form is null) return RedirectToAction(nameof(Details), new { id });
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Edit(VisitFormViewModel model, bool finalize)
    {
        if (ModelState.IsValid)
        {
            var result = await _emr.SaveAsync(model, UserId, finalize);
            if (result.Success)
            {
                TempData["Success"] = finalize ? "Visit record finalized." : "Draft saved.";
                return finalize ? RedirectToAction(nameof(Details), new { id = model.Id }) : RedirectToAction(nameof(Edit), new { id = model.Id });
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        await _emr.FillFormContextAsync(model);
        return View(model);
    }
}
