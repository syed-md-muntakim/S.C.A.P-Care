using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface IPrescriptionService
{
    Task<(PrescriptionFormViewModel? Form, int? ExistingId, string? Error)> OpenForVisitAsync(int visitId, string doctorId);
    Task<PrescriptionFormViewModel?> GetEditFormAsync(int id, string doctorId);
    Task FillContextAsync(PrescriptionFormViewModel model, string doctorId);
    Task<(ServiceResult Result, int? Id)> SaveAsync(PrescriptionFormViewModel model, string doctorId, bool issue);
    Task<InteractionReport> CheckAsync(CheckRequest request, string doctorId);
    Task<ServiceResult> CancelAsync(int id, string? reason, string doctorId);
    Task<PrescriptionDetailsViewModel?> GetDetailsAsync(int id, string userId, string role);
    Task<PrescriptionIndexViewModel> GetIndexAsync(PrescriptionFilter filter, string userId, string role);
    Task<List<MedicineOption>> SearchMedicinesAsync(string? term);
}

/// <summary>
/// Sprint 4 #15. A doctor writes a prescription from an EMR visit (one per visit). While writing, the form asks for an interaction check;
/// when the prescription is issued the server checks again, so the warning cannot be skipped. Serious warnings (Major, Contraindicated, allergy)
/// need the doctor to confirm and give a reason, which is kept on the record. An issued prescription is locked; it can only be cancelled.
/// </summary>
public class PrescriptionService : IPrescriptionService
{
    private const string Stale = "This prescription was changed by someone else. Please reload and try again.";
    private const int MaxItems = 20;

    private readonly IPrescriptionRepository _repo;
    private readonly IVisitRepository _visits;
    private readonly IDrugInteractionChecker _checker;
    private readonly IPatientAccountService _patients;

    public PrescriptionService(IPrescriptionRepository repo, IVisitRepository visits, IDrugInteractionChecker checker, IPatientAccountService patients)
    {
        _repo = repo; _visits = visits; _checker = checker; _patients = patients;
    }

    // ------------------------------------------------------------------ write
    public async Task<(PrescriptionFormViewModel? Form, int? ExistingId, string? Error)> OpenForVisitAsync(int visitId, string doctorId)
    {
        var v = await _visits.GetAsync(visitId, track: false);
        if (v is null || v.DoctorId != doctorId) return (null, null, "Visit record not found.");

        var live = await _repo.LiveForVisitAsync(visitId);
        if (live is not null) return (null, live.Id, null);

        var form = new PrescriptionFormViewModel { VisitId = visitId, Items = new List<PrescriptionItemInput> { new() } };
        await FillContextAsync(form, doctorId);
        return (form, null, null);
    }

    public async Task<PrescriptionFormViewModel?> GetEditFormAsync(int id, string doctorId)
    {
        var p = await _repo.GetAsync(id, track: false);
        if (p is null || p.DoctorId != doctorId || p.Status != PrescriptionStatus.Draft) return null;

        var form = new PrescriptionFormViewModel
        {
            Id = p.Id, VisitId = p.VisitRecordId, Notes = p.Notes, Number = p.PrescriptionNumber,
            Items = p.Items.OrderBy(i => i.Id).Select(i => new PrescriptionItemInput
            {
                MedicineId = i.MedicineId, DrugName = i.DrugName, GenericName = i.GenericName, Strength = i.Strength, DosageForm = i.DosageForm,
                Dose = i.Dose, Frequency = i.Frequency, DurationDays = i.DurationDays, Instructions = i.Instructions
            }).ToList()
        };
        if (form.Items.Count == 0) form.Items.Add(new PrescriptionItemInput());
        await FillContextAsync(form, doctorId);
        return form;
    }

    public async Task FillContextAsync(PrescriptionFormViewModel m, string doctorId)
    {
        var v = await _visits.GetAsync(m.VisitId, track: false);
        if (v is null) return;
        m.VisitDate = v.VisitDate; m.Diagnosis = v.Diagnosis;
        m.Patient = await BannerAsync(v.PatientId, v.Patient?.FullName);
        if (m.Items.Count == 0) m.Items.Add(new PrescriptionItemInput());
    }

    public async Task<(ServiceResult Result, int? Id)> SaveAsync(PrescriptionFormViewModel m, string doctorId, bool issue)
    {
        var visit = await _visits.GetAsync(m.VisitId, track: false);
        if (visit is null || visit.DoctorId != doctorId) return (ServiceResult.Fail("Visit record not found."), null);

        var items = (m.Items ?? new()).Where(i => !string.IsNullOrWhiteSpace(i.DrugName)).ToList();
        if (items.Count == 0) return (ServiceResult.Fail("Add at least one medicine."), null);
        if (items.Count > MaxItems) return (ServiceResult.Fail($"A prescription can have at most {MaxItems} medicines."), null);
        if (items.Any(i => string.IsNullOrWhiteSpace(i.Dose) || string.IsNullOrWhiteSpace(i.Frequency) || i.DurationDays is < 1 or > 365))
            return (ServiceResult.Fail("Every medicine needs a dose, how often and a duration of 1 to 365 days."), null);

        Prescription p;
        if (m.Id is { } id)
        {
            var existing = await _repo.GetAsync(id, track: true);
            if (existing is null || existing.DoctorId != doctorId) return (ServiceResult.Fail("Prescription not found."), null);
            if (existing.Status != PrescriptionStatus.Draft) return (ServiceResult.Fail("An issued prescription cannot be edited. Cancel it and write a new one."), null);
            p = existing;
            _repo.RemoveItems(p.Items.ToList());
            p.Items.Clear();
        }
        else
        {
            if (await _repo.LiveForVisitAsync(m.VisitId) is not null) return (ServiceResult.Fail("This visit already has a prescription."), null);
            p = new Prescription
            {
                PrescriptionNumber = await _repo.NextNumberAsync(ClinicTime.Today),
                VisitRecordId = m.VisitId, PatientId = visit.PatientId, DoctorId = doctorId
            };
            _repo.Add(p);
        }

        p.Notes = string.IsNullOrWhiteSpace(m.Notes) ? null : m.Notes.Trim();
        foreach (var i in items)
            p.Items.Add(new PrescriptionItem
            {
                MedicineId = i.MedicineId, DrugName = i.DrugName.Trim(), GenericName = Clean(i.GenericName), Strength = Clean(i.Strength), DosageForm = Clean(i.DosageForm),
                Dose = i.Dose.Trim(), Frequency = i.Frequency.Trim(), DurationDays = i.DurationDays, Instructions = Clean(i.Instructions)
            });

        if (issue)
        {
            var report = await RunCheckAsync(visit.PatientId, items, p.Id == 0 ? null : p.Id);
            if (report.RequiresOverride && (!m.Acknowledge || string.IsNullOrWhiteSpace(m.OverrideReason)))
            {
                if (p.Id == 0) _repo.Detach(p);
                return (ServiceResult.Fail("This prescription has a serious warning (see the red boxes). Tick the confirmation and write why you are continuing, or change the medicines."), null);
            }
            p.Status = PrescriptionStatus.Issued;
            p.IssuedDate = ClinicTime.Today; p.IssuedAt = DateTime.UtcNow;
            p.OverrideReason = report.RequiresOverride ? Trim(m.OverrideReason!.Trim(), 500) : null;
            p.WarningSummary = report.HasAny ? Trim(Summarise(report), 3000) : null;
        }

        try { await _repo.SaveAsync(); }
        catch (DbUpdateException)
        {
            return (ServiceResult.Fail(m.Id is null ? "This visit already has a prescription." : Stale), null);
        }
        return (ServiceResult.Ok(), p.Id);
    }

    // ------------------------------------------------------------------ interaction check (AJAX from the form)
    public async Task<InteractionReport> CheckAsync(CheckRequest r, string doctorId)
    {
        var visit = await _visits.GetAsync(r.VisitId, track: false);
        if (visit is null || visit.DoctorId != doctorId) return new InteractionReport();
        return await RunCheckAsync(visit.PatientId, (r.Items ?? new()).Where(i => !string.IsNullOrWhiteSpace(i.DrugName)).ToList(), r.PrescriptionId);
    }

    private async Task<InteractionReport> RunCheckAsync(string patientId, List<PrescriptionItemInput> items, int? exceptPrescriptionId)
    {
        var drugs = items.Select(i => new DrugRef(i.DrugName, i.GenericName)).ToList();

        // medicines from earlier issued prescriptions that are probably still being taken
        var today = ClinicTime.Today;
        foreach (var old in await _repo.IssuedForPatientAsync(patientId, exceptPrescriptionId))
        {
            if (old.IssuedDate is not { } issued) continue;
            foreach (var oi in old.Items)
                if (issued.AddDays(oi.DurationDays) >= today) drugs.Add(new DrugRef(oi.DrugName, oi.GenericName, IsExisting: true));
        }

        var account = await _patients.GetAccountAsync(patientId);
        return await _checker.CheckAsync(drugs, account?.Allergies);
    }

    private static string Summarise(InteractionReport r)
    {
        var lines = new List<string>();
        lines.AddRange(r.Allergies);
        lines.AddRange(r.Duplicates);
        lines.AddRange(r.Interactions.Select(w => $"[{w.Severity}] {w.DrugA} + {w.DrugB}{(w.WithCurrentMedicine ? " (current medicine)" : "")}: {w.Effect}"));
        return string.Join("\n", lines);
    }

    // ------------------------------------------------------------------ cancel an issued prescription
    public async Task<ServiceResult> CancelAsync(int id, string? reason, string doctorId)
    {
        if (string.IsNullOrWhiteSpace(reason)) return ServiceResult.Fail("Give a reason for cancelling the prescription.");
        var p = await _repo.GetAsync(id, track: true);
        if (p is null || p.DoctorId != doctorId) return ServiceResult.Fail("Prescription not found.");
        if (p.Status != PrescriptionStatus.Issued) return ServiceResult.Fail("Only an issued prescription can be cancelled.");

        p.Status = PrescriptionStatus.Cancelled;
        p.CancelReason = Trim(reason.Trim(), 300);
        try { await _repo.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ read
    public async Task<PrescriptionDetailsViewModel?> GetDetailsAsync(int id, string userId, string role)
    {
        var p = await _repo.GetAsync(id, track: false);
        if (p is null) return null;

        var isOwner = role == Roles.Doctor && p.DoctorId == userId;
        var canRead = isOwner || (role == Roles.Patient && p.PatientId == userId && p.Status != PrescriptionStatus.Draft);
        if (!canRead) return null;

        return new PrescriptionDetailsViewModel
        {
            Id = p.Id, Role = role, Number = p.PrescriptionNumber, Status = p.Status, IssuedDate = p.IssuedDate,
            Patient = await BannerAsync(p.PatientId, p.Patient?.FullName),
            DoctorName = NameFormat.Doctor(p.Doctor?.FullName ?? "Doctor"), Specialty = p.Doctor?.Specialty,
            VisitId = p.VisitRecordId, VisitDate = p.VisitRecord?.VisitDate ?? default, Diagnosis = p.VisitRecord?.Diagnosis,
            Notes = p.Notes, CancelReason = p.CancelReason,
            WarningSummary = isOwner ? p.WarningSummary : null, OverrideReason = isOwner ? p.OverrideReason : null,
            Items = p.Items.OrderBy(i => i.Id).Select(i => new PrescriptionLine
            {
                DrugName = i.DrugName, GenericName = i.GenericName, Strength = i.Strength, DosageForm = i.DosageForm,
                Dose = i.Dose, Frequency = i.Frequency, DurationDays = i.DurationDays, Instructions = i.Instructions
            }).ToList(),
            CanEdit = isOwner && p.Status == PrescriptionStatus.Draft,
            CanCancel = isOwner && p.Status == PrescriptionStatus.Issued
        };
    }

    public async Task<PrescriptionIndexViewModel> GetIndexAsync(PrescriptionFilter f, string userId, string role)
    {
        f.DoctorId = role == Roles.Doctor ? userId : null;
        f.PatientId = role == Roles.Patient ? userId : null;
        f.IssuedOnly = role == Roles.Patient;

        var list = await _repo.SearchAsync(f);
        return new PrescriptionIndexViewModel
        {
            Role = role, Filter = f,
            Items = list.Select(p => new PrescriptionListItem
            {
                Id = p.Id, Number = p.PrescriptionNumber, Date = p.IssuedDate ?? DateOnly.FromDateTime(ClinicTime.FromUtc(p.CreatedAt)),
                PatientName = p.Patient?.FullName ?? "Patient", DoctorName = NameFormat.Doctor(p.Doctor?.FullName ?? "Doctor"),
                Medicines = string.Join(", ", p.Items.OrderBy(i => i.Id).Select(i => i.DrugName)), Status = p.Status
            }).ToList()
        };
    }

    public async Task<List<MedicineOption>> SearchMedicinesAsync(string? term) =>
        (await _repo.SearchMedicinesAsync(term ?? string.Empty, 12)).Select(m => new MedicineOption
        {
            Id = m.Id, Name = m.Name, GenericName = m.GenericName, Strength = m.Strength, DosageForm = m.DosageForm, InStock = m.QuantityInStock > 0
        }).ToList();

    // ------------------------------------------------------------------ helpers
    private async Task<PatientBanner> BannerAsync(string patientId, string? fallbackName)
    {
        var a = await _patients.GetAccountAsync(patientId);
        if (a is null) return new PatientBanner { PatientId = patientId, Name = fallbackName ?? string.Empty };
        return new PatientBanner
        {
            PatientId = patientId, Name = a.FullName, UserName = a.UserName, Code = a.PatientCode, Age = a.Age, Gender = a.Gender,
            BloodGroup = a.BloodGroup, Allergies = a.Allergies, ChronicConditions = a.ChronicConditions
        };
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];
}
