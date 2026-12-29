using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Services;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Controllers;

/// <summary>Sprint 4 #15: admin keeps the drug interaction rules used by the prescription check.</summary>
[Authorize(Roles = Roles.Admin)]
public class DrugInteractionsController : Controller
{
    private readonly IDrugRuleService _rules;
    public DrugInteractionsController(IDrugRuleService rules) => _rules = rules;

    public async Task<IActionResult> Index(string? q, InteractionSeverity? severity, bool includeInactive) =>
        View(await _rules.ListAsync(q, severity, includeInactive));

    public IActionResult Create() => View(new DrugRuleFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Create(DrugRuleFormViewModel model) => Save(model, "Rule added.");

    public async Task<IActionResult> Edit(int id)
    {
        var form = await _rules.GetFormAsync(id);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(DrugRuleFormViewModel model) => Save(model, "Rule updated.");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int id, bool active)
    {
        var r = await _rules.SetActiveAsync(id, active);
        if (r.Success) TempData["Success"] = active ? "Rule switched on." : "Rule switched off."; else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Index), new { includeInactive = true });
    }

    private async Task<IActionResult> Save(DrugRuleFormViewModel model, string okMessage)
    {
        if (ModelState.IsValid)
        {
            var r = await _rules.SaveAsync(model);
            if (r.Success) { TempData["Success"] = okMessage; return RedirectToAction(nameof(Index)); }
            ModelState.AddModelError(string.Empty, r.Error!);
        }
        return View(model);
    }
}
