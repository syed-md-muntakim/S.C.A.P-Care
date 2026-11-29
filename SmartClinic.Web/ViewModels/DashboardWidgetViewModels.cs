using SmartClinic.Web.Models;

namespace SmartClinic.Web.ViewModels;

// ---------------------------------------------------------------- shared small records (read-only dashboard data)
public sealed record DailyCount(string Label, int Count);
public sealed record LowStockItem(int Id, string Name, string Unit, int Quantity, int ReorderLevel);
public sealed record TimelineSlot(string Start, string End, string State, string? Label);
public sealed record DoctorDay(bool OnLeave, string? LeaveReason, IReadOnlyList<TimelineSlot> Slots);
public sealed record ShiftLine(string Day, string Time, int SlotMinutes);
public sealed record LeaveLine(string Dates, string Type, string? Reason);
public sealed record ProfileStatus(int Percent, IReadOnlyList<string> Missing);

// ---------------------------------------------------------------- admin widgets
public class AdminKpiViewModel
{
    public int ApprovedDoctors { get; set; }
    public int PendingDoctors { get; set; }
    public int Patients { get; set; }
    public int AppointmentsToday { get; set; }
    public int WaitingNow { get; set; }
    public int BedsAvailable { get; set; }
    public int BedsTotal { get; set; }
    public int LowStock { get; set; }
}

public class BedOccupancyViewModel
{
    public int Available { get; set; }
    public int Occupied { get; set; }
    public int Maintenance { get; set; }
    public int AvailableBeds { get; set; }
    public int TotalBeds { get; set; }
    public int AvailableCabins { get; set; }
    public int TotalCabins { get; set; }
    public int Total => Available + Occupied + Maintenance;
}

public class TrendViewModel
{
    public List<DailyCount> Days { get; set; } = new();
    public int Total => Days.Sum(d => d.Count);
}

public sealed record NextAppointmentViewModel(AppointmentListItem? Item);

// ---------------------------------------------------------------- doctor widgets
public class DoctorKpiViewModel
{
    public int TodayTotal { get; set; }
    public int Waiting { get; set; }
    public int CompletedToday { get; set; }
    public string? NextPatientName { get; set; }
    public string? NextPatientTime { get; set; }
}

public class ScheduleOverviewViewModel
{
    public List<ShiftLine> Shifts { get; set; } = new();
    public List<LeaveLine> Leaves { get; set; } = new();
}
