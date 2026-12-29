using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 4 #18: analytics dashboard. Admin: whole clinic. Doctor: own work only.</summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Doctor)]
public class AnalyticsController : Controller
{
    private readonly IAnalyticsService _analytics;
    public AnalyticsController(IAnalyticsService analytics) => _analytics = analytics;

    public async Task<IActionResult> Index(int days = 30)
    {
        var role = User.IsInRole(Roles.Admin) ? Roles.Admin : Roles.Doctor;
        return View(await _analytics.BuildAsync(days, User.FindFirstValue(ClaimTypes.NameIdentifier)!, role));
    }
}
