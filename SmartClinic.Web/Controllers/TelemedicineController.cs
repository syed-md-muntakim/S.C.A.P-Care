using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 3 #7: telemedicine. Video appointments are booked on the normal booking page; this controller lists them and opens the room.</summary>
[Authorize]
public class TelemedicineController : Controller
{
    private readonly ITelemedicineService _tele;
    public TelemedicineController(ITelemedicineService tele) => _tele = tele;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Admin) ? Roles.Admin : User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    public async Task<IActionResult> Index(string? scope) => View(await _tele.GetIndexAsync(UserId, Role, scope));

    // The Join buttons land here.
    public IActionResult Join(int id) => RedirectToAction(nameof(Room), new { id });

    // The call page: the video room is shown inside the app (only for the patient, the doctor or the admin, and only inside the join window).
    public async Task<IActionResult> Room(int id)
    {
        var (result, room) = await _tele.GetRoomAsync(id, UserId, Role);
        if (!result.Success || room is null)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        return View(room);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin + "," + Roles.Doctor)]
    public async Task<IActionResult> Regenerate(int id)
    {
        var result = await _tele.RegenerateLinkAsync(id, UserId, Role);
        if (result.Success) TempData["Success"] = "A new video link was created. Patients get it from the Join button.";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }
}
