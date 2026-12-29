using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

/// <summary>A drug in the check. IsExisting marks a medicine from an earlier prescription that is probably still being taken.</summary>
public sealed record DrugRef(string Name, string? Generic, bool IsExisting = false);

public interface IDrugInteractionChecker
{
    Task<InteractionReport> CheckAsync(IReadOnlyList<DrugRef> drugs, string? allergies);
}

/// <summary>
/// Sprint 4 #15. Compares the prescribed drugs with each other, with the patient's current medicines and with the allergies in the
/// patient profile. A drug belongs to a rule group when its generic name (or brand name) contains one of the group's terms.
/// This is decision support: it does not replace the doctor's judgement.
/// </summary>
public class DrugInteractionChecker : IDrugInteractionChecker
{
    // Allergy words that stand for a whole drug family.
    private static readonly Dictionary<string, string[]> Families = new()
    {
        ["penicillin"] = new[] { "penicillin", "amoxicillin", "ampicillin", "cloxacillin", "flucloxacillin", "piperacillin", "amoxiclav", "co-amoxiclav", "augmentin" },
        ["sulfa"] = new[] { "sulfamethoxazole", "co-trimoxazole", "cotrimoxazole", "sulfasalazine", "sulfadiazine" },
        ["sulpha"] = new[] { "sulfamethoxazole", "co-trimoxazole", "cotrimoxazole", "sulfasalazine", "sulfadiazine" },
        ["nsaid"] = new[] { "ibuprofen", "diclofenac", "naproxen", "ketorolac", "indomethacin", "piroxicam", "celecoxib", "etoricoxib", "aceclofenac", "mefenamic", "meloxicam", "aspirin" },
        ["cephalosporin"] = new[] { "cefixime", "cefuroxime", "ceftriaxone", "cefalexin", "cephalexin", "cefadroxil", "cefpodoxime", "cefotaxime", "ceftazidime" },
        ["macrolide"] = new[] { "azithromycin", "clarithromycin", "erythromycin" },
        ["quinolone"] = new[] { "ciprofloxacin", "levofloxacin", "norfloxacin", "ofloxacin", "moxifloxacin" },
        ["statin"] = new[] { "simvastatin", "atorvastatin", "rosuvastatin", "lovastatin", "pravastatin" }
    };

    private readonly IPrescriptionRepository _repo;
    public DrugInteractionChecker(IPrescriptionRepository repo) => _repo = repo;

    public async Task<InteractionReport> CheckAsync(IReadOnlyList<DrugRef> drugs, string? allergies)
    {
        var report = new InteractionReport();
        if (drugs.Count == 0) return report;

        var texts = drugs.Select(d => (d.Generic ?? "").Trim().ToLowerInvariant() + " | " + d.Name.Trim().ToLowerInvariant()).ToList();

        // 1. the same medicine twice
        for (var i = 0; i < drugs.Count; i++)
            for (var j = i + 1; j < drugs.Count; j++)
            {
                if (drugs[i].IsExisting && drugs[j].IsExisting) continue;
                var a = Key(drugs[i]); var b = Key(drugs[j]);
                if (a.Length > 0 && a == b)
                    report.Duplicates.Add(drugs[i].IsExisting || drugs[j].IsExisting
                        ? $"{drugs[i].Name} is already in a current prescription of this patient."
                        : $"{drugs[i].Name} is listed more than once.");
            }

        // 2. drug against drug
        var rules = await _repo.ActiveRulesAsync();
        var seen = new HashSet<string>();
        foreach (var rule in rules)
        {
            var termsA = Split(rule.TermsA); var termsB = Split(rule.TermsB);
            for (var i = 0; i < drugs.Count; i++)
                for (var j = i + 1; j < drugs.Count; j++)
                {
                    if (drugs[i].IsExisting && drugs[j].IsExisting) continue;
                    var hit = (Has(texts[i], termsA) && Has(texts[j], termsB)) || (Has(texts[j], termsA) && Has(texts[i], termsB));
                    if (!hit || !seen.Add($"{rule.Id}:{i}:{j}")) continue;

                    report.Interactions.Add(new InteractionWarning
                    {
                        Severity = rule.Severity, DrugA = drugs[i].Name, DrugB = drugs[j].Name,
                        Effect = rule.Effect, Management = rule.Management,
                        WithCurrentMedicine = drugs[i].IsExisting || drugs[j].IsExisting
                    });
                }
        }
        report.Interactions = report.Interactions.OrderByDescending(w => w.Severity).ToList();

        // 3. allergies (only the drugs being prescribed now)
        foreach (var token in AllergyTokens(allergies))
        {
            var words = Families.TryGetValue(token, out var family) ? family : new[] { token };
            for (var i = 0; i < drugs.Count; i++)
            {
                if (drugs[i].IsExisting) continue;
                if (Has(texts[i], words) || (token.Length >= 4 && words.Length == 1 && words[0].Contains(Key(drugs[i])) && Key(drugs[i]).Length >= 4))
                    report.Allergies.Add($"The patient has a recorded allergy to \"{token}\": {drugs[i].Name} may not be safe.");
            }
        }
        report.Allergies = report.Allergies.Distinct().ToList();
        return report;
    }

    private static string Key(DrugRef d) => (string.IsNullOrWhiteSpace(d.Generic) ? d.Name : d.Generic).Trim().ToLowerInvariant();

    private static string[] Split(string terms) =>
        terms.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => t.ToLowerInvariant()).Where(t => t.Length > 0).ToArray();

    private static bool Has(string text, string[] terms) => terms.Any(t => text.Contains(t));

    private static IEnumerable<string> AllergyTokens(string? allergies)
    {
        if (string.IsNullOrWhiteSpace(allergies)) return Array.Empty<string>();
        var parts = allergies.ToLowerInvariant()
            .Split(new[] { ',', ';', '/', '\n', '\r', '|', '(', ')' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var tokens = new List<string>();
        foreach (var part in parts)
        {
            var p = part.Replace(" allergy", "").Replace("allergic to", "").Replace(" and ", " ").Trim();
            if (p.Length < 3 || p is "none" or "nil" or "nka" or "n/a" or "nkda" || p.StartsWith("no ") || p.StartsWith("not ")) continue;
            var family = Families.Keys.FirstOrDefault(k => p.Contains(k));
            tokens.Add(family ?? p);
        }
        return tokens.Distinct();
    }
}
