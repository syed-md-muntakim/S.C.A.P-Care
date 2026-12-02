using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.ViewComponents;

// Each widget is one ViewComponent (class here, markup in Views/Shared/Components/<Name>/Default.cshtml),
// so later sprints can add their own widget without touching these.

public class AdminKpisViewComponent : ViewComponent
{
    private readonly IAppointmentService _appts;
    private readonly IQueueService _queue;
    private readonly IBedService _beds;
    private readonly IMedicineInventoryService _meds;

    public AdminKpisViewComponent(IAppointmentService appts, IQueueService queue, IBedService beds, IMedicineInventoryService meds)
    {
        _appts = appts; _queue = queue; _beds = beds; _meds = meds;
    }

    public async Task<IViewComponentResult> InvokeAsync(int approvedDoctors, int pendingDoctors, int patients)
    {
        var beds = await _beds.GetSummaryAsync();
        var vm = new AdminKpiViewModel
        {
            ApprovedDoctors = approvedDoctors, PendingDoctors = pendingDoctors, Patients = patients,
            AppointmentsToday = await _appts.CountTodayAsync(),
            WaitingNow = await _queue.CountWaitingTodayAsync(),
            BedsAvailable = beds.AvailableBeds + beds.AvailableCabins,
            BedsTotal = beds.TotalBeds + beds.TotalCabins,
            LowStock = (await _meds.GetSummaryAsync()).LowStockMedicines
        };
        return View(vm);
    }
}

public class PendingDoctorsViewComponent : ViewComponent
{
    public IViewComponentResult Invoke(List<ApplicationUser> doctors) => View(doctors);
}

public class BedOccupancyViewComponent : ViewComponent
{
    private readonly IBedService _beds;
    public BedOccupancyViewComponent(IBedService beds) => _beds = beds;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var s = await _beds.GetSummaryAsync();
        return View(new BedOccupancyViewModel
        {
            Available = s.AvailableBeds + s.AvailableCabins,
            Occupied = s.Occupied, Maintenance = s.Maintenance,
            AvailableBeds = s.AvailableBeds, TotalBeds = s.TotalBeds,
            AvailableCabins = s.AvailableCabins, TotalCabins = s.TotalCabins
        });
    }
}

public class AppointmentsTrendViewComponent : ViewComponent
{
    private readonly IDashboardService _dash;
    public AppointmentsTrendViewComponent(IDashboardService dash) => _dash = dash;

    public async Task<IViewComponentResult> InvokeAsync(int days = 7) =>
        View(new TrendViewModel { Days = (await _dash.AppointmentsLastDaysAsync(days)).ToList() });
}

public class LowStockViewComponent : ViewComponent
{
    private readonly IDashboardService _dash;
    public LowStockViewComponent(IDashboardService dash) => _dash = dash;

    public async Task<IViewComponentResult> InvokeAsync() => View(await _dash.LowStockAsync(6));
}
