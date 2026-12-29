using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 4 #17: result upload workflow. Admin (lab desk) enters results; the ordering doctor reviews and releases; the patient reads.</summary>
[Authorize]
public class LabResultsController : Controller
{
    private readonly ILabResultService _results;
    public LabResultsController(ILabResultService results) => _results = results;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Admin) ? Roles.Admin : User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Enter(int id)
    {
        var form = await _results.GetFormAsync(id);
        if (form is null) { TempData["Error"] = "Results can only be entered after the sample is collected and before they are released."; return RedirectToAction("Details", "Lab", new { id }); }
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin), RequestSizeLimit(30_000_000)]
    public async Task<IActionResult> Enter(LabResultFormViewModel model)
    {
        if (ModelState.IsValid)
        {
            var r = await _results.SaveAsync(model, UserId);
            if (r.Success) { TempData["Success"] = "Results saved and sent to the doctor for review."; return RedirectToAction("Details", "Lab", new { id = model.OrderId }); }
            ModelState.AddModelError(string.Empty, r.Error!);
        }
        var fresh = await _results.GetFormAsync(model.OrderId);
        if (fresh is null) return RedirectToAction("Details", "Lab", new { id = model.OrderId });
        model.Number = fresh.Number; model.PatientName = fresh.PatientName; model.IsUpdate = fresh.IsUpdate; model.Files = fresh.Files;
        foreach (var l in model.Lines)
        {
            var src = fresh.Lines.FirstOrDefault(x => x.ItemId == l.ItemId);
            l.TestCode = src?.TestCode; l.TestName = src?.TestName;
        }
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin + "," + Roles.Doctor)]
    public async Task<IActionResult> Release(int id, string? comment)
    {
        var r = await _results.ReleaseAsync(id, comment, UserId, Role);
        if (r.Success) TempData["Success"] = "Results released to the patient."; else TempData["Error"] = r.Error;
        return RedirectToAction("Details", "Lab", new { id });
    }

    public async Task<IActionResult> Download(int id)
    {
        var (file, error) = await _results.GetFileAsync(id, UserId, Role);
        if (file is null) return NotFound(error);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> DeleteFile(int id, int orderId)
    {
        var r = await _results.DeleteFileAsync(id);
        if (r.Success) TempData["Success"] = "File removed."; else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Enter), new { id = orderId });
    }
}
