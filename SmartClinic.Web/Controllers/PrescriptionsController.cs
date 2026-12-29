using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 4 #15: e-prescription with drug-interaction warning. Doctors write from an EMR visit; patients read their own.</summary>
[Authorize(Roles = Roles.Doctor + "," + Roles.Patient)]
public class PrescriptionsController : Controller
{
    private readonly IPrescriptionService _rx;
    public PrescriptionsController(IPrescriptionService rx) => _rx = rx;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    public async Task<IActionResult> Index([FromQuery] PrescriptionFilter filter) => View(await _rx.GetIndexAsync(filter, UserId, Role));

    public async Task<IActionResult> Details(int id)
    {
        var vm = await _rx.GetDetailsAsync(id, UserId, Role);
        return vm is null ? NotFound() : View(vm);
    }

    // ---------------------------------------------------------------- doctor: write
    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Write(int visitId)
    {
        var (form, existingId, error) = await _rx.OpenForVisitAsync(visitId, UserId);
        if (existingId is { } id)
        {
            var d = await _rx.GetDetailsAsync(id, UserId, Role);
            return d is { CanEdit: true } ? RedirectToAction(nameof(Edit), new { id }) : RedirectToAction(nameof(Details), new { id });
        }
        if (form is null) { TempData["Error"] = error; return RedirectToAction("Index", "Emr"); }
        return View("Form", form);
    }

    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Edit(int id)
    {
        var form = await _rx.GetEditFormAsync(id, UserId);
        return form is null ? RedirectToAction(nameof(Details), new { id }) : View("Form", form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Save(PrescriptionFormViewModel model, bool issue)
    {
        if (ModelState.IsValid)
        {
            var (result, id) = await _rx.SaveAsync(model, UserId, issue);
            if (result.Success)
            {
                TempData["Success"] = issue ? "Prescription issued." : "Draft saved.";
                return issue ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Edit), new { id });
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        await _rx.FillContextAsync(model, UserId);
        return View("Form", model);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var r = await _rx.CancelAsync(id, reason, UserId);
        if (r.Success) TempData["Success"] = "Prescription cancelled."; else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------------------------------------------------------------- AJAX used by the form
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Check([FromBody] CheckRequest request)
    {
        var report = await _rx.CheckAsync(request, UserId);
        return Json(new { report.Interactions, report.Allergies, report.Duplicates, report.RequiresOverride, report.HasAny });
    }

    [HttpGet, Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Medicines(string? q) => Json(await _rx.SearchMedicinesAsync(q));
}
