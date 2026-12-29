using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 4 #14: patient feedback and rating. Patient writes, doctor reads and replies, admin moderates.</summary>
[Authorize]
public class FeedbackController : Controller
{
    private readonly IFeedbackService _feedback;
    public FeedbackController(IFeedbackService feedback) => _feedback = feedback;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Admin) ? Roles.Admin : User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    // Patient: my reviews and visits waiting for a rating. Doctor: reviews about me. Admin: all reviews.
    public async Task<IActionResult> Index([FromQuery] FeedbackFilter filter) => View(await _feedback.GetIndexAsync(filter, UserId, Role));

    [Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> Create(int appointmentId)
    {
        var (form, error) = await _feedback.GetFormAsync(appointmentId, UserId);
        if (form is null) { TempData["Error"] = error; return RedirectToAction(nameof(Index)); }
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> Create(FeedbackFormViewModel model)
    {
        if (ModelState.IsValid)
        {
            var r = await _feedback.SaveAsync(model, UserId);
            if (r.Success) { TempData["Success"] = "Thank you for your feedback."; return RedirectToAction(nameof(Index)); }
            ModelState.AddModelError(string.Empty, r.Error!);
        }
        var (form, _) = await _feedback.GetFormAsync(model.AppointmentId, UserId);
        if (form is null) return RedirectToAction(nameof(Index));
        model.DoctorName = form.DoctorName; model.Specialty = form.Specialty; model.Date = form.Date; model.IsEdit = form.IsEdit;
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Reply(int id, string? reply) => Back(await _feedback.ReplyAsync(id, reply, UserId), "Reply posted.");

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> SetHidden(int id, bool hidden, string? reason) =>
        Back(await _feedback.SetHiddenAsync(id, hidden, reason), hidden ? "Review hidden." : "Review is visible again.");

    private IActionResult Back(ServiceResult r, string okMessage)
    {
        if (r.Success) TempData["Success"] = okMessage; else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Index));
    }
}
