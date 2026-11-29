using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.ViewComponents;

public class DoctorKpisViewComponent : ViewComponent
{
    private readonly IAppointmentService _appts;
    private readonly IQueueService _queue;
    public DoctorKpisViewComponent(IAppointmentService appts, IQueueService queue) { _appts = appts; _queue = queue; }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var doctorId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var queue = await _queue.GetDoctorQueueAsync(doctorId, canControl: true);

        // Next patient: first still-booked appointment today that has not finished yet.
        var today = await _appts.GetListAsync(new AppointmentListQuery { Scope = "today", Status = AppointmentStatus.Booked }, doctorId, Roles.Doctor);
        var now = ClinicTime.TimeNow;
        var next = today.Items.FirstOrDefault(a => a.End > now);

        return View(new DoctorKpiViewModel
        {
            TodayTotal = await _appts.CountTodayForDoctorAsync(doctorId),
            Waiting = queue?.Waiting.Count ?? 0,
            CompletedToday = queue?.Completed.Count ?? 0,
            NextPatientName = next?.PatientName,
            NextPatientTime = next?.Start.Hm()
        });
    }
}

/// <summary>Live: the dashboard wraps this in #liveRegion, and DoctorController.QueueSnapshot re-renders it.</summary>
public class QueueSnapshotViewComponent : ViewComponent
{
    private readonly IQueueService _queue;
    public QueueSnapshotViewComponent(IQueueService queue) => _queue = queue;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var doctorId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var queue = await _queue.GetDoctorQueueAsync(doctorId, canControl: true);
        return queue is null ? Content(string.Empty) : View(queue);
    }
}

public class TodayTimelineViewComponent : ViewComponent
{
    private readonly IDashboardService _dash;
    public TodayTimelineViewComponent(IDashboardService dash) => _dash = dash;

    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await _dash.DoctorDayAsync(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!));
}

public class ScheduleOverviewViewComponent : ViewComponent
{
    private readonly IDashboardService _dash;
    public ScheduleOverviewViewComponent(IDashboardService dash) => _dash = dash;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var doctorId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        return View(new ScheduleOverviewViewModel
        {
            Shifts = (await _dash.ActiveShiftsAsync(doctorId)).ToList(),
            Leaves = (await _dash.UpcomingLeavesAsync(doctorId, 3)).ToList()
        });
    }
}
