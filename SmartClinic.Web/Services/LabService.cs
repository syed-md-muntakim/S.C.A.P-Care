using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public sealed record LabOrderResult(bool Success, string? Error = null, int? OrderId = null)
{
    public static LabOrderResult Ok(int id) => new(true, null, id);
    public static LabOrderResult Fail(string error) => new(false, error);
}

public interface ILabService
{
    Task<LabCatalogViewModel> GetCatalogAsync(LabTestFilter filter, string role);
    Task<LabTestFormViewModel?> GetTestFormAsync(int? id);
    Task FillTestListsAsync(LabTestFormViewModel model);
    Task<ServiceResult> SaveTestAsync(LabTestFormViewModel model);
    Task<ServiceResult> SetTestActiveAsync(int id, bool active);

    Task<(LabOrderFormViewModel? Form, string? Error)> NewOrderFormAsync(IEnumerable<int> testIds, int? visitId, string? patientId, string actorId, string role);
    Task FillOrderListsAsync(LabOrderFormViewModel model);
    Task<LabOrderResult> CreateOrderAsync(LabOrderFormViewModel model, string actorId, string role);

    Task<LabOrdersViewModel> GetOrdersAsync(LabOrderFilter filter, string userId, string role);
    Task<List<LabOrderListItem>> ListOrdersAsync(LabOrderFilter filter, string userId, string role);
    Task<LabOrderDetailsViewModel?> GetOrderAsync(int id, string userId, string role);
    Task<ServiceResult> CollectSampleAsync(int id);
    Task<ServiceResult> CancelAsync(int id, string userId, string role);
}

/// <summary>
/// Sprint 3 #9. Admin keeps the test catalog; everyone can filter it. Admin or a doctor orders tests for a patient
/// (a doctor can also order straight from an EMR visit). Patients see their own orders. Result upload is Sprint 4.
/// </summary>
public class LabService : ILabService
{
    private const string Stale = "This order was changed by someone else. Please reload and try again.";
    private readonly ILabRepository _lab;
    private readonly IVisitRepository _visits;
    private readonly UserManager<ApplicationUser> _users;

    public LabService(ILabRepository lab, IVisitRepository visits, UserManager<ApplicationUser> users)
    {
        _lab = lab; _visits = visits; _users = users;
    }

    // ------------------------------------------------------------------ catalog
    public async Task<LabCatalogViewModel> GetCatalogAsync(LabTestFilter f, string role)
    {
        var isAdmin = role == Roles.Admin;
        var items = await _lab.SearchTestsAsync(f, includeInactive: isAdmin && f.IncludeInactive);
        if (!isAdmin) f.IncludeInactive = false;
        if (role != Roles.Doctor) f.VisitId = null;       // only a doctor can order from a visit

        return new LabCatalogViewModel
        {
            Filter = f,
            Items = items.Select(ToItem).ToList(),
            Categories = await _lab.CategoriesAsync(),
            SampleTypes = await _lab.SampleTypesAsync(),
            CanOrder = role is Roles.Admin or Roles.Doctor,
            CanManage = isAdmin
        };
    }

    public async Task<LabTestFormViewModel?> GetTestFormAsync(int? id)
    {
        var form = new LabTestFormViewModel();
        if (id is { } testId)
        {
            var t = await _lab.GetTestAsync(testId);
            if (t is null) return null;
            form = new LabTestFormViewModel
            {
                Id = t.Id, Code = t.Code, Name = t.Name, Category = t.Category, SampleType = t.SampleType, Description = t.Description,
                Price = t.Price, TurnaroundHours = t.TurnaroundHours, RequiresFasting = t.RequiresFasting, IsActive = t.IsActive
            };
        }
        await FillTestListsAsync(form);
        return form;
    }

    public async Task FillTestListsAsync(LabTestFormViewModel m)
    {
        m.Categories = await _lab.CategoriesAsync();
        m.SampleTypes = await _lab.SampleTypesAsync();
    }

    public async Task<ServiceResult> SaveTestAsync(LabTestFormViewModel m)
    {
        var code = m.Code.Trim().ToUpperInvariant();
        if (await _lab.CodeExistsAsync(code, m.Id)) return ServiceResult.Fail($"Code {code} is already used by another test.");

        LabTest test;
        if (m.Id is { } id)
        {
            var existing = await _lab.GetTestAsync(id);
            if (existing is null) return ServiceResult.Fail("Test not found.");
            test = existing;
        }
        else
        {
            test = new LabTest();
            _lab.AddTest(test);
        }

        test.Code = code;
        test.Name = m.Name.Trim();
        test.Category = m.Category.Trim();
        test.SampleType = m.SampleType.Trim();
        test.Description = Clean(m.Description);
        test.Price = Math.Round(m.Price, 2, MidpointRounding.AwayFromZero);
        test.TurnaroundHours = m.TurnaroundHours;
        test.RequiresFasting = m.RequiresFasting;
        test.IsActive = m.IsActive;

        try { await _lab.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail("The test could not be saved. The code may already be in use."); }
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SetTestActiveAsync(int id, bool active)
    {
        var t = await _lab.GetTestAsync(id);
        if (t is null) return ServiceResult.Fail("Test not found.");
        t.IsActive = active;
        await _lab.SaveAsync();
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ ordering
    public async Task<(LabOrderFormViewModel? Form, string? Error)> NewOrderFormAsync(
        IEnumerable<int> testIds, int? visitId, string? patientId, string actorId, string role)
    {
        var ids = testIds.Distinct().ToList();
        if (ids.Count == 0) return (null, "Select at least one test.");

        var form = new LabOrderFormViewModel { TestIds = ids, PatientId = patientId };
        if (visitId is { } vid)
        {
            var v = await _visits.GetAsync(vid, track: false);
            if (v is null || role != Roles.Doctor || v.DoctorId != actorId) return (null, "Visit not found.");
            form.VisitId = v.Id; form.AppointmentId = v.AppointmentId; form.PatientId = v.PatientId;
        }

        await FillOrderListsAsync(form);
        if (form.Tests.Count == 0) return (null, "The selected tests are not available.");
        return (form, null);
    }

    public async Task FillOrderListsAsync(LabOrderFormViewModel m)
    {
        var tests = (await _lab.GetTestsAsync(m.TestIds)).Where(t => t.IsActive).ToList();
        m.Tests = tests.Select(ToItem).ToList();
        m.Total = tests.Sum(t => t.Price);

        m.PatientLocked = m.VisitId is not null;
        if (m.PatientLocked)
        {
            m.PatientName = m.PatientId is null ? null : (await _users.FindByIdAsync(m.PatientId))?.FullName;
        }
        else
        {
            m.Patients = (await _users.GetUsersInRoleAsync(Roles.Patient)).Where(p => p.IsActive).OrderBy(p => p.FullName)
                .Select(p => new SelectListItem($"{p.FullName} ({p.UserName})", p.Id)).ToList();
        }
    }

    public async Task<LabOrderResult> CreateOrderAsync(LabOrderFormViewModel m, string actorId, string role)
    {
        if (role is not (Roles.Admin or Roles.Doctor)) return LabOrderResult.Fail("You cannot order lab tests.");
        var ids = m.TestIds.Distinct().ToList();
        if (ids.Count == 0) return LabOrderResult.Fail("Select at least one test.");

        var tests = (await _lab.GetTestsAsync(ids)).Where(t => t.IsActive).ToList();
        if (tests.Count != ids.Count) return LabOrderResult.Fail("One or more selected tests are no longer available.");

        var order = new LabOrder
        {
            OrderedAt = ClinicTime.Now, Priority = m.Priority, ClinicalNotes = Clean(m.ClinicalNotes), OrderedById = actorId,
            DoctorId = role == Roles.Doctor ? actorId : null
        };

        if (m.VisitId is { } vid)
        {
            var v = await _visits.GetAsync(vid, track: false);
            if (v is null || role != Roles.Doctor || v.DoctorId != actorId) return LabOrderResult.Fail("Visit not found.");
            order.VisitRecordId = v.Id; order.AppointmentId = v.AppointmentId; order.PatientId = v.PatientId;
        }
        else
        {
            var patient = m.PatientId is null ? null : await _users.FindByIdAsync(m.PatientId);
            if (patient is null || !patient.IsActive || !await _users.IsInRoleAsync(patient, Roles.Patient))
                return LabOrderResult.Fail("Select a valid, active patient.");
            order.PatientId = patient.Id;
        }

        foreach (var t in tests)
            order.Items.Add(new LabOrderItem { LabTestId = t.Id, TestCode = t.Code, TestName = t.Name, SampleType = t.SampleType, Price = t.Price });
        order.TotalAmount = order.Items.Sum(i => i.Price);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            order.OrderNumber = await _lab.NextOrderNumberAsync(ClinicTime.Today);
            _lab.AddOrder(order);
            try
            {
                await _lab.SaveAsync();
                return LabOrderResult.Ok(order.Id);
            }
            catch (DbUpdateException) { _lab.DiscardPendingAdds(); }   // the order number was taken a moment ago: try the next one
        }
        return LabOrderResult.Fail("Could not save the order right now. Please try again.");
    }

    // ------------------------------------------------------------------ orders
    public async Task<LabOrdersViewModel> GetOrdersAsync(LabOrderFilter f, string userId, string role) =>
        new() { Role = role, Filter = f, Items = await ListOrdersAsync(f, userId, role) };

    public async Task<List<LabOrderListItem>> ListOrdersAsync(LabOrderFilter f, string userId, string role)
    {
        Scope(f, userId, role);
        return (await _lab.SearchOrdersAsync(f)).Select(o => new LabOrderListItem
        {
            Id = o.Id, Number = o.OrderNumber, PatientName = o.Patient?.FullName ?? "Patient",
            DoctorName = o.Doctor is null ? null : NameFormat.Doctor(o.Doctor.FullName),
            OrderedAt = o.OrderedAt, Status = o.Status, Priority = o.Priority,
            TestCount = o.Items.Count, TestNames = string.Join(", ", o.Items.OrderBy(i => i.Id).Select(i => i.TestName)),
            Total = o.TotalAmount
        }).ToList();
    }

    public async Task<LabOrderDetailsViewModel?> GetOrderAsync(int id, string userId, string role)
    {
        var o = await _lab.GetOrderAsync(id, track: false);
        if (o is null || !CanSee(o, userId, role)) return null;

        return new LabOrderDetailsViewModel
        {
            Id = o.Id, Number = o.OrderNumber, Status = o.Status, Priority = o.Priority,
            PatientName = o.Patient?.FullName ?? "Patient", PatientUserName = o.Patient?.UserName,
            DoctorName = o.Doctor is null ? null : NameFormat.Doctor(o.Doctor.FullName),
            OrderedAt = o.OrderedAt, SampleCollectedAt = o.SampleCollectedAt, ClinicalNotes = o.ClinicalNotes,
            VisitRecordId = role == Roles.Patient ? null : o.VisitRecordId, Total = o.TotalAmount, Role = role,
            Items = o.Items.OrderBy(i => i.Id).Select(i => new LabLineView { Code = i.TestCode, Name = i.TestName, SampleType = i.SampleType, Price = i.Price }).ToList(),
            CanCollect = role == Roles.Admin && o.Status == LabOrderStatus.Ordered,
            CanCancel = o.Status == LabOrderStatus.Ordered && (role == Roles.Admin || (role == Roles.Doctor && o.DoctorId == userId))
        };
    }

    public async Task<ServiceResult> CollectSampleAsync(int id)
    {
        var o = await _lab.GetOrderAsync(id, track: true);
        if (o is null) return ServiceResult.Fail("Order not found.");
        if (o.Status != LabOrderStatus.Ordered) return ServiceResult.Fail("Only newly ordered tests can be marked as collected.");

        o.Status = LabOrderStatus.SampleCollected; o.SampleCollectedAt = ClinicTime.Now;
        return await SaveAsync();
    }

    public async Task<ServiceResult> CancelAsync(int id, string userId, string role)
    {
        var o = await _lab.GetOrderAsync(id, track: true);
        if (o is null || !CanSee(o, userId, role)) return ServiceResult.Fail("Order not found.");
        if (role == Roles.Patient) return ServiceResult.Fail("You cannot cancel this order.");
        if (o.Status != LabOrderStatus.Ordered) return ServiceResult.Fail("Only orders that are still waiting for the sample can be cancelled.");

        o.Status = LabOrderStatus.Cancelled;
        return await SaveAsync();
    }

    // ------------------------------------------------------------------ helpers
    private static void Scope(LabOrderFilter f, string userId, string role)
    {
        f.PatientId = role == Roles.Patient ? userId : null;
        f.DoctorId = role == Roles.Doctor ? userId : null;
    }

    private static bool CanSee(LabOrder o, string userId, string role) =>
        role == Roles.Admin || (role == Roles.Doctor && o.DoctorId == userId) || (role == Roles.Patient && o.PatientId == userId);

    private async Task<ServiceResult> SaveAsync()
    {
        try { await _lab.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    private static LabTestItem ToItem(LabTest t) => new()
    {
        Id = t.Id, Code = t.Code, Name = t.Name, Category = t.Category, SampleType = t.SampleType, Description = t.Description,
        Price = t.Price, TurnaroundHours = t.TurnaroundHours, RequiresFasting = t.RequiresFasting, IsActive = t.IsActive
    };

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
