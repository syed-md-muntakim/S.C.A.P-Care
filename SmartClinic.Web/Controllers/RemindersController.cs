using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 3 #13: admin view of the automatic e-mail / SMS reminders.</summary>
[Authorize(Roles = Roles.Admin)]
public class RemindersController : Controller
{
    private readonly IReminderService _reminders;
    private readonly UserManager<ApplicationUser> _users;

    public RemindersController(IReminderService reminders, UserManager<ApplicationUser> users)
    {
        _reminders = reminders; _users = users;
    }

    public async Task<IActionResult> Index([FromQuery] ReminderFilter filter)
    {
        var vm = await _reminders.GetIndexAsync(filter);
        vm.LoggedInEmail = (await _users.GetUserAsync(User))?.Email ?? string.Empty;
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunNow()
    {
        var r = await _reminders.ProcessDueAsync(HttpContext.RequestAborted);
        TempData["Success"] = r.Sent + r.Failed == 0 ? "Nothing is due right now." : $"{r.Sent} message(s) sent, {r.Failed} failed.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TestEmail(string? to)
    {
        var me = await _users.GetUserAsync(User);
        var address = string.IsNullOrWhiteSpace(to) ? me?.Email ?? string.Empty : to.Trim();
        var result = await _reminders.SendTestEmailAsync(address);
        if (result.Success) TempData["Success"] = $"Test e-mail sent to {address}. Check the inbox (and spam).";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }
}
