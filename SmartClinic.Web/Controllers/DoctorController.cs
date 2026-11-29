using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;

namespace SmartClinic.Web.Controllers;

[Authorize(Roles = Roles.Doctor)]
public class DoctorController : Controller
{
    public IActionResult Dashboard() => View();

    // Live refresh of the queue widget (called by queue-live.js when SignalR reports a change).
    public IActionResult QueueSnapshot() => ViewComponent("QueueSnapshot");
}
