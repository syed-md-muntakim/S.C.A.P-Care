using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface IDrugRuleService
{
    Task<DrugRulesViewModel> ListAsync(string? q, InteractionSeverity? severity, bool includeInactive);
    Task<DrugRuleFormViewModel?> GetFormAsync(int id);
    Task<ServiceResult> SaveAsync(DrugRuleFormViewModel model);
    Task<ServiceResult> SetActiveAsync(int id, bool active);
}

/// <summary>Sprint 4 #15: the admin keeps the list of interaction rules that the prescription check uses.</summary>
public class DrugRuleService : IDrugRuleService
{
    private readonly IPrescriptionRepository _repo;
    public DrugRuleService(IPrescriptionRepository repo) => _repo = repo;

    public async Task<DrugRulesViewModel> ListAsync(string? q, InteractionSeverity? severity, bool includeInactive) => new()
    {
        Q = q, Severity = severity, IncludeInactive = includeInactive, Items = await _repo.SearchRulesAsync(q, severity, includeInactive)
    };

    public async Task<DrugRuleFormViewModel?> GetFormAsync(int id)
    {
        var r = await _repo.GetRuleAsync(id, track: false);
        return r is null ? null : new DrugRuleFormViewModel
        {
            Id = r.Id, GroupA = r.GroupA, TermsA = r.TermsA, GroupB = r.GroupB, TermsB = r.TermsB,
            Severity = r.Severity, Effect = r.Effect, Management = r.Management, IsActive = r.IsActive
        };
    }

    public async Task<ServiceResult> SaveAsync(DrugRuleFormViewModel m)
    {
        var termsA = Normalise(m.TermsA); var termsB = Normalise(m.TermsB);
        if (termsA.Length == 0 || termsB.Length == 0) return ServiceResult.Fail("Both groups need at least one drug name.");

        DrugInteraction rule;
        if (m.Id is { } id)
        {
            var existing = await _repo.GetRuleAsync(id, track: true);
            if (existing is null) return ServiceResult.Fail("Rule not found.");
            rule = existing;
        }
        else { rule = new DrugInteraction(); _repo.AddRule(rule); }

        rule.GroupA = m.GroupA.Trim(); rule.TermsA = termsA; rule.GroupB = m.GroupB.Trim(); rule.TermsB = termsB;
        rule.Severity = m.Severity; rule.Effect = m.Effect.Trim();
        rule.Management = string.IsNullOrWhiteSpace(m.Management) ? null : m.Management.Trim();
        rule.IsActive = m.IsActive;

        try { await _repo.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail("The rule could not be saved. Please try again."); }
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SetActiveAsync(int id, bool active)
    {
        var r = await _repo.GetRuleAsync(id, track: true);
        if (r is null) return ServiceResult.Fail("Rule not found.");
        r.IsActive = active;
        await _repo.SaveAsync();
        return ServiceResult.Ok();
    }

    private static string Normalise(string terms) =>
        string.Join(",", terms.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => t.ToLowerInvariant()).Distinct());
}
