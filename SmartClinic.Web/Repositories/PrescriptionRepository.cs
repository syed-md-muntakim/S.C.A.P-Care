using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Repositories;

public interface IPrescriptionRepository
{
    Task<Prescription?> GetAsync(int id, bool track);
    Task<Prescription?> LiveForVisitAsync(int visitId);
    Task<List<Prescription>> ForVisitAsync(int visitId);
    Task<List<Prescription>> SearchAsync(PrescriptionFilter filter);
    Task<List<Prescription>> IssuedForPatientAsync(string patientId, int? exceptId);
    Task<string> NextNumberAsync(DateOnly date);
    Task<List<Medicine>> SearchMedicinesAsync(string term, int take);
    void Add(Prescription prescription);
    void RemoveItems(IEnumerable<PrescriptionItem> items);
    void Detach(Prescription prescription);

    // interaction rules
    Task<List<DrugInteraction>> ActiveRulesAsync();
    Task<List<DrugInteraction>> SearchRulesAsync(string? q, InteractionSeverity? severity, bool includeInactive);
    Task<DrugInteraction?> GetRuleAsync(int id, bool track);
    void AddRule(DrugInteraction rule);

    Task SaveAsync();
}

public class PrescriptionRepository : IPrescriptionRepository
{
    private readonly AppDbContext _db;
    public PrescriptionRepository(AppDbContext db) => _db = db;

    public Task<Prescription?> GetAsync(int id, bool track)
    {
        var q = _db.Prescriptions.Include(p => p.Items).Include(p => p.Patient).Include(p => p.Doctor).Include(p => p.VisitRecord).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(p => p.Id == id);
    }

    /// <summary>The visit's prescription that is not cancelled (there can be only one).</summary>
    public Task<Prescription?> LiveForVisitAsync(int visitId) =>
        _db.Prescriptions.Include(p => p.Items).FirstOrDefaultAsync(p => p.VisitRecordId == visitId && p.Status != PrescriptionStatus.Cancelled);

    public Task<List<Prescription>> ForVisitAsync(int visitId) =>
        _db.Prescriptions.AsNoTracking().Include(p => p.Items).Where(p => p.VisitRecordId == visitId).OrderByDescending(p => p.Id).ToListAsync();

    public Task<List<Prescription>> SearchAsync(PrescriptionFilter f)
    {
        var q = _db.Prescriptions.AsNoTracking().Include(p => p.Items).Include(p => p.Patient).Include(p => p.Doctor).AsQueryable();
        if (f.DoctorId is not null) q = q.Where(p => p.DoctorId == f.DoctorId);
        if (f.PatientId is not null) q = q.Where(p => p.PatientId == f.PatientId);
        if (f.IssuedOnly) q = q.Where(p => p.Status != PrescriptionStatus.Draft);
        if (f.Status is { } status) q = q.Where(p => p.Status == status);
        if (f.From is { } from) q = q.Where(p => p.IssuedDate >= from || (p.IssuedDate == null && p.CreatedAt >= ClinicTime.ToUtc(from.ToDateTime(TimeOnly.MinValue))));
        if (f.To is { } to) q = q.Where(p => p.IssuedDate <= to || (p.IssuedDate == null && p.CreatedAt < ClinicTime.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue))));
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            q = q.Where(p => p.PrescriptionNumber.Contains(term) || p.Patient!.FullName.Contains(term) || p.Items.Any(i => i.DrugName.Contains(term)));
        }
        return q.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(f.Take).ToListAsync();
    }

    public Task<List<Prescription>> IssuedForPatientAsync(string patientId, int? exceptId) =>
        _db.Prescriptions.AsNoTracking().Include(p => p.Items)
            .Where(p => p.PatientId == patientId && p.Status == PrescriptionStatus.Issued && (exceptId == null || p.Id != exceptId))
            .OrderByDescending(p => p.IssuedDate).Take(30).ToListAsync();

    public async Task<string> NextNumberAsync(DateOnly date)
    {
        var prefix = $"RX-{date:yyyyMM}-";
        var last = await _db.Prescriptions.IgnoreQueryFilters()
            .Where(p => p.PrescriptionNumber.StartsWith(prefix))
            .OrderByDescending(p => p.PrescriptionNumber).Select(p => p.PrescriptionNumber).FirstOrDefaultAsync();
        var seq = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{seq:D4}";
    }

    /// <summary>Medicines of the clinic inventory that are not expired.</summary>
    public Task<List<Medicine>> SearchMedicinesAsync(string term, int take)
    {
        var today = DateTime.UtcNow.Date;
        var q = _db.Medicines.AsNoTracking().Where(m => m.ExpiryDate == null || m.ExpiryDate >= today);
        if (!string.IsNullOrWhiteSpace(term))
        {
            var t = term.Trim();
            q = q.Where(m => m.Name.Contains(t) || (m.GenericName != null && m.GenericName.Contains(t)));
        }
        return q.OrderBy(m => m.Name).Take(take).ToListAsync();
    }

    public void Add(Prescription prescription) => _db.Prescriptions.Add(prescription);
    public void RemoveItems(IEnumerable<PrescriptionItem> items) => _db.PrescriptionItems.RemoveRange(items);
    public void Detach(Prescription prescription)
    {
        foreach (var item in prescription.Items) _db.Entry(item).State = EntityState.Detached;
        _db.Entry(prescription).State = EntityState.Detached;
    }

    public Task<List<DrugInteraction>> ActiveRulesAsync() => _db.DrugInteractions.AsNoTracking().Where(r => r.IsActive).ToListAsync();

    public Task<List<DrugInteraction>> SearchRulesAsync(string? q, InteractionSeverity? severity, bool includeInactive)
    {
        var query = _db.DrugInteractions.AsNoTracking().AsQueryable();
        if (!includeInactive) query = query.Where(r => r.IsActive);
        if (severity is { } s) query = query.Where(r => r.Severity == s);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            query = query.Where(r => r.GroupA.Contains(t) || r.GroupB.Contains(t) || r.TermsA.Contains(t) || r.TermsB.Contains(t) || r.Effect.Contains(t));
        }
        return query.OrderByDescending(r => r.Severity).ThenBy(r => r.GroupA).ThenBy(r => r.GroupB).Take(300).ToListAsync();
    }

    public Task<DrugInteraction?> GetRuleAsync(int id, bool track) =>
        track ? _db.DrugInteractions.FirstOrDefaultAsync(r => r.Id == id) : _db.DrugInteractions.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);

    public void AddRule(DrugInteraction rule) => _db.DrugInteractions.Add(rule);
    public Task SaveAsync() => _db.SaveChangesAsync();
}
