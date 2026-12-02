using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.ViewComponents;

public class NextAppointmentViewComponent : ViewComponent
{
    private readonly IAppointmentService _appts;
    public NextAppointmentViewComponent(IAppointmentService appts) => _appts = appts;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var id = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var list = await _appts.GetListAsync(new AppointmentListQuery { Scope = "upcoming", Status = AppointmentStatus.Booked }, id, Roles.Patient);
        var today = ClinicTime.Today; var now = ClinicTime.TimeNow;
        var next = list.Items.FirstOrDefault(a => a.Date > today || a.End > now);   // skip today's slots that already ended
        return View(new NextAppointmentViewModel(next));
    }
}

public class UpcomingAppointmentsViewComponent : ViewComponent
{
    private readonly IAppointmentService _appts;
    public UpcomingAppointmentsViewComponent(IAppointmentService appts) => _appts = appts;

    public async Task<IViewComponentResult> InvokeAsync(int take = 5)
    {
        var id = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var list = await _appts.GetListAsync(new AppointmentListQuery { Scope = "upcoming", Status = AppointmentStatus.Booked }, id, Roles.Patient);
        var today = ClinicTime.Today; var now = ClinicTime.TimeNow;
        return View(list.Items.Where(a => a.Date > today || a.End > now).Take(take).ToList());
    }
}

/// <summary>Live: wrapped in #liveRegion on the dashboard; PatientController.TokenSnapshot re-renders it.</summary>
public class MyTokenTodayViewComponent : ViewComponent
{
    private readonly IQueueService _queue;
    public MyTokenTodayViewComponent(IQueueService queue) => _queue = queue;

    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await _queue.GetMyQueueAsync(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!));
}

public class ProfileCompletenessViewComponent : ViewComponent
{
    private readonly IDashboardService _dash;
    public ProfileCompletenessViewComponent(IDashboardService dash) => _dash = dash;

    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await _dash.PatientProfileAsync(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!));
}
