using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 3 #9: lab test filtering and ordering. Admin manages the catalog; admin and doctors order; patients see their own orders.</summary>
[Authorize]
public class LabController : Controller
{
    private const string Staff = Roles.Admin + "," + Roles.Doctor;
    private readonly ILabService _lab;
    private readonly ILabResultService _results;
    public LabController(ILabService lab, ILabResultService results) { _lab = lab; _results = results; }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Role => User.IsInRole(Roles.Admin) ? Roles.Admin : User.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;

    // ---------------------------------------------------------------- catalog (all roles can filter; staff can tick tests to order)
    public async Task<IActionResult> Index([FromQuery] LabTestFilter filter) => View(await _lab.GetCatalogAsync(filter, Role));

    // ---------------------------------------------------------------- admin: catalog management
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create() => View(await _lab.GetTestFormAsync(null));

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create(LabTestFormViewModel model) => await Save(model, "Test added.");

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var form = await _lab.GetTestFormAsync(id);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Edit(LabTestFormViewModel model) => await Save(model, "Test updated.");

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> SetActive(int id, bool active)
    {
        var r = await _lab.SetTestActiveAsync(id, active);
        if (r.Success) TempData["Success"] = active ? "Test is offered again." : "Test switched off. It no longer appears for ordering.";
        else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Index), new { IncludeInactive = true });
    }

    private async Task<IActionResult> Save(LabTestFormViewModel model, string okMessage)
    {
        if (ModelState.IsValid)
        {
            var r = await _lab.SaveTestAsync(model);
            if (r.Success) { TempData["Success"] = okMessage; return RedirectToAction(nameof(Index)); }
            ModelState.AddModelError(string.Empty, r.Error!);
        }
        await _lab.FillTestListsAsync(model);
        return View(model);
    }

    // ---------------------------------------------------------------- staff: place an order
    [Authorize(Roles = Staff)]
    public async Task<IActionResult> Order(List<int>? testIds, int? visitId, string? patientId)
    {
        var (form, error) = await _lab.NewOrderFormAsync(testIds ?? new List<int>(), visitId, patientId, UserId, Role);
        if (form is null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index), new { visitId });
        }
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Staff)]
    public async Task<IActionResult> Order(LabOrderFormViewModel model)
    {
        if (ModelState.IsValid)
        {
            var r = await _lab.CreateOrderAsync(model, UserId, Role);
            if (r.Success) { TempData["Success"] = "Lab order placed."; return RedirectToAction(nameof(Details), new { id = r.OrderId }); }
            ModelState.AddModelError(string.Empty, r.Error!);
        }
        await _lab.FillOrderListsAsync(model);
        return View(model);
    }

    // ---------------------------------------------------------------- orders (admin: all, doctor: own, patient: own)
    public async Task<IActionResult> Orders([FromQuery] LabOrderFilter filter) => View(await _lab.GetOrdersAsync(filter, UserId, Role));

    public async Task<IActionResult> Details(int id)
    {
        var vm = await _lab.GetOrderAsync(id, UserId, Role);
        if (vm is null) return NotFound();
        vm.Results = await _results.GetViewAsync(id, UserId, Role);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Collect(int id) => Back(await _lab.CollectSampleAsync(id), id, "Sample marked as collected.");

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Staff)]
    public async Task<IActionResult> Cancel(int id) => Back(await _lab.CancelAsync(id, UserId, Role), id, "Lab order cancelled.");

    private IActionResult Back(ServiceResult r, int id, string okMessage)
    {
        if (r.Success) TempData["Success"] = okMessage; else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Details), new { id });
    }
}
