using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Services;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 2 #11: billing and invoices with discounts and insurance. Admin manages; patients read their own.</summary>
[Authorize]
public class BillingController : Controller
{
    private readonly IBillingService _billing;
    public BillingController(IBillingService billing) => _billing = billing;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    // ---------------------------------------------------------------- admin: list
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Index([FromQuery] InvoiceFilter filter) => View(await _billing.GetIndexAsync(filter));

    // ---------------------------------------------------------------- admin: create
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create(int? appointmentId, string? patientId)
    {
        var (form, error) = await _billing.NewFormAsync(appointmentId, patientId);
        if (form is null) { TempData["Error"] = error; return RedirectToAction(nameof(Index)); }
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create(InvoiceFormViewModel model)
    {
        if (ModelState.IsValid)
        {
            var result = await _billing.CreateAsync(model, UserId);
            if (result.Success)
            {
                TempData["Success"] = "Invoice created.";
                return RedirectToAction(nameof(Details), new { id = result.InvoiceId });
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        await _billing.FillListsAsync(model);
        return View(model);
    }

    // ---------------------------------------------------------------- admin: edit (unpaid only)
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var form = await _billing.EditFormAsync(id);
        if (form is null) { TempData["Error"] = "Only existing, unpaid invoices can be edited."; return RedirectToAction(nameof(Index)); }
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Edit(InvoiceFormViewModel model)
    {
        if (ModelState.IsValid)
        {
            var result = await _billing.UpdateAsync(model);
            if (result.Success) { TempData["Success"] = "Invoice updated."; return RedirectToAction(nameof(Details), new { id = model.Id }); }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        await _billing.FillListsAsync(model);
        return View(model);
    }

    // ---------------------------------------------------------------- admin or the patient it belongs to
    [Authorize(Roles = Roles.Admin + "," + Roles.Patient)]
    public async Task<IActionResult> Details(int id)
    {
        var vm = await _billing.GetDetailsAsync(id, UserId, User.IsInRole(Roles.Admin));
        return vm is null ? NotFound() : View(vm);
    }

    // ---------------------------------------------------------------- patient: my invoices
    [Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> MyInvoices() => View(await _billing.MyInvoicesAsync(UserId));

    // ---------------------------------------------------------------- admin: status changes
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> MarkPaid(PayInvoiceModel model) =>
        Back(await _billing.MarkPaidAsync(model), model.Id, "Payment recorded. The invoice is now paid.");

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Cancel(int id) => Back(await _billing.CancelAsync(id), id, "Invoice cancelled.");

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> SettleInsurance(int id) => Back(await _billing.SettleInsuranceAsync(id), id, "Insurance claim marked as settled.");

    private IActionResult Back(ServiceResult r, int id, string okMessage)
    {
        if (r.Success) TempData["Success"] = okMessage; else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Details), new { id });
    }
}
