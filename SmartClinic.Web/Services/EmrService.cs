using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface IEmrService
{
    Task<EmrIndexViewModel> SearchPatientsAsync(string? q);
    Task<(ServiceResult Result, int? VisitId)> OpenForAppointmentAsync(int appointmentId, string doctorId);
    Task<VisitFormViewModel?> GetEditFormAsync(int id, string doctorId);
    Task FillFormContextAsync(VisitFormViewModel model);
    Task<ServiceResult> SaveAsync(VisitFormViewModel model, string doctorId, bool finalize);
    Task<VisitDetailsViewModel?> GetDetailsAsync(int id, string userId, string role);
    Task<PatientHistoryViewModel?> GetHistoryAsync(string? patientId, VisitHistoryFilter filter, string userId, string role);
}

/// <summary>
/// Sprint 3 #5. A doctor opens an EMR entry from an appointment, writes it as a Draft and Finalizes it (locked).
/// Doctors can read the finalized history of any patient and their own drafts. A patient reads only their own finalized visits.
/// Admin has no access to clinical notes.
/// </summary>
public class EmrService : IEmrService
{
    private const string Stale = "This record was changed by someone else. Please reload and try again.";
    private readonly IVisitRepository _visits;
    private readonly IAppointmentRepository _appts;
    private readonly ILabRepository _lab;
    private readonly IPatientAccountService _patients;
    private readonly IPrescriptionRepository _rx;

    public EmrService(IVisitRepository visits, IAppointmentRepository appts, ILabRepository lab, IPatientAccountService patients, IPrescriptionRepository rx)
    {
        _visits = visits; _appts = appts; _lab = lab; _patients = patients; _rx = rx;
    }

    // ------------------------------------------------------------------ doctor: find a patient
    public async Task<EmrIndexViewModel> SearchPatientsAsync(string? q)
    {
        var all = await _patients.ListPatientsAsync();
        var term = q?.Trim();
        var list = all.Where(p => p.IsActive && (string.IsNullOrEmpty(term)
                || p.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || p.UserName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || p.PatientCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (p.Phone ?? "").Contains(term)))
            .OrderBy(p => p.FullName).Take(50).ToList();

        var summaries = await _visits.SummariesAsync(list.Select(p => p.UserId));
        return new EmrIndexViewModel
        {
            Q = q,
            Patients = list.Select(p =>
            {
                summaries.TryGetValue(p.UserId, out var s);
                return new EmrPatientRow
                {
                    UserId = p.UserId, Name = p.FullName, UserName = p.UserName, Code = p.PatientCode, Phone = p.Phone,
                    Visits = s.Count, LastVisit = s.Count > 0 ? s.Last : null
                };
            }).ToList()
        };
    }

    // ------------------------------------------------------------------ doctor: open / edit / finalize
    public async Task<(ServiceResult Result, int? VisitId)> OpenForAppointmentAsync(int appointmentId, string doctorId)
    {
        var appt = await _appts.GetAsync(appointmentId);
        if (appt is null || appt.DoctorId != doctorId) return (ServiceResult.Fail("Appointment not found."), null);
        if (appt.Status == AppointmentStatus.Cancelled) return (ServiceResult.Fail("A cancelled appointment has no visit record."), null);
        if (appt.AppointmentDate > ClinicTime.Today) return (ServiceResult.Fail("The visit record can be opened on the day of the appointment."), null);

        var existing = await _visits.ByAppointmentAsync(appointmentId);
        if (existing is not null) return (ServiceResult.Ok(), existing.Id);

        var visit = new VisitRecord { AppointmentId = appt.Id, PatientId = appt.PatientId, DoctorId = doctorId, VisitDate = appt.AppointmentDate };
        _visits.Add(visit);
        try { await _visits.SaveAsync(); }
        catch (DbUpdateException)
        {   // another request created it first (the unique index fired)
            _visits.Detach(visit);
            existing = await _visits.ByAppointmentAsync(appointmentId);
            if (existing is null) return (ServiceResult.Fail("Could not open the visit record. Please try again."), null);
            return (ServiceResult.Ok(), existing.Id);
        }
        return (ServiceResult.Ok(), visit.Id);
    }

    public async Task<VisitFormViewModel?> GetEditFormAsync(int id, string doctorId)
    {
        var v = await _visits.GetAsync(id, track: false);
        if (v is null || v.DoctorId != doctorId || v.Status != VisitStatus.Draft) return null;

        var form = new VisitFormViewModel
        {
            Id = v.Id, VisitDate = v.VisitDate,
            ChiefComplaint = v.ChiefComplaint, HistoryOfIllness = v.HistoryOfIllness, Examination = v.Examination,
            Diagnosis = v.Diagnosis, TreatmentPlan = v.TreatmentPlan, Advice = v.Advice, FollowUpDate = v.FollowUpDate,
            SystolicBp = v.SystolicBp, DiastolicBp = v.DiastolicBp, HeartRate = v.HeartRate, TemperatureC = v.TemperatureC,
            WeightKg = v.WeightKg, HeightCm = v.HeightCm, OxygenSaturation = v.OxygenSaturation
        };
        await FillFormContextAsync(form);
        return form;
    }

    public async Task FillFormContextAsync(VisitFormViewModel m)
    {
        var v = await _visits.GetAsync(m.Id, track: false);
        if (v is null) return;
        m.VisitDate = v.VisitDate;
        m.DoctorName = NameFormat.Doctor(v.Doctor?.FullName ?? "Doctor");
        m.Patient = await BannerAsync(v.PatientId, v.Patient?.FullName);
    }

    public async Task<ServiceResult> SaveAsync(VisitFormViewModel m, string doctorId, bool finalize)
    {
        var v = await _visits.GetAsync(m.Id, track: true);
        if (v is null || v.DoctorId != doctorId) return ServiceResult.Fail("Visit record not found.");
        if (v.Status != VisitStatus.Draft) return ServiceResult.Fail("This record is finalized and can no longer be edited.");

        if ((m.SystolicBp is null) != (m.DiastolicBp is null)) return ServiceResult.Fail("Enter both systolic and diastolic blood pressure.");
        if (m.SystolicBp is { } sys && m.DiastolicBp is { } dia && sys <= dia) return ServiceResult.Fail("Systolic pressure must be higher than diastolic.");
        if (m.FollowUpDate is { } fu && fu < v.VisitDate) return ServiceResult.Fail("The follow-up date cannot be before the visit date.");
        if (finalize && (string.IsNullOrWhiteSpace(m.ChiefComplaint) || string.IsNullOrWhiteSpace(m.Diagnosis)))
            return ServiceResult.Fail("Chief complaint and diagnosis are required to finalize the record.");

        v.ChiefComplaint = Clean(m.ChiefComplaint); v.HistoryOfIllness = Clean(m.HistoryOfIllness); v.Examination = Clean(m.Examination);
        v.Diagnosis = Clean(m.Diagnosis); v.TreatmentPlan = Clean(m.TreatmentPlan); v.Advice = Clean(m.Advice); v.FollowUpDate = m.FollowUpDate;
        v.SystolicBp = m.SystolicBp; v.DiastolicBp = m.DiastolicBp; v.HeartRate = m.HeartRate; v.TemperatureC = m.TemperatureC;
        v.WeightKg = m.WeightKg; v.HeightCm = m.HeightCm; v.OxygenSaturation = m.OxygenSaturation;

        if (finalize)
        {
            v.Status = VisitStatus.Finalized;
            v.FinalizedAt = DateTime.UtcNow;
            if (v.AppointmentId is { } aid)
            {   // the visit is documented, so the appointment is done (same SaveChanges)
                var appt = await _appts.GetAsync(aid);
                if (appt is { Status: AppointmentStatus.Booked }) appt.Status = AppointmentStatus.Completed;
            }
        }

        try { await _visits.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ read
    public async Task<VisitDetailsViewModel?> GetDetailsAsync(int id, string userId, string role)
    {
        var v = await _visits.GetAsync(id, track: false);
        if (v is null) return null;

        var isOwner = role == Roles.Doctor && v.DoctorId == userId;
        var canRead = role switch
        {
            Roles.Doctor => isOwner || v.Status == VisitStatus.Finalized,
            Roles.Patient => v.PatientId == userId && v.Status == VisitStatus.Finalized,
            _ => false
        };
        if (!canRead) return null;

        var labs = await _lab.OrdersForVisitAsync(v.Id);
        var rxList = await _rx.ForVisitAsync(v.Id);
        var rx = rxList.FirstOrDefault(r => r.Status != PrescriptionStatus.Cancelled);
        if (role == Roles.Patient && rx is { Status: PrescriptionStatus.Draft }) rx = null;
        return new VisitDetailsViewModel
        {
            Id = v.Id, Role = role, Status = v.Status, VisitDate = v.VisitDate, FinalizedAt = v.FinalizedAt,
            Patient = await BannerAsync(v.PatientId, v.Patient?.FullName),
            DoctorName = NameFormat.Doctor(v.Doctor?.FullName ?? "Doctor"), Specialty = v.Doctor?.Specialty,
            Mode = v.Appointment?.Mode,
            ChiefComplaint = v.ChiefComplaint, HistoryOfIllness = v.HistoryOfIllness, Examination = v.Examination, Diagnosis = v.Diagnosis,
            TreatmentPlan = v.TreatmentPlan, Advice = v.Advice, FollowUpDate = v.FollowUpDate,
            SystolicBp = v.SystolicBp, DiastolicBp = v.DiastolicBp, HeartRate = v.HeartRate, TemperatureC = v.TemperatureC,
            WeightKg = v.WeightKg, HeightCm = v.HeightCm, Bmi = v.Bmi, OxygenSaturation = v.OxygenSaturation,
            LabOrders = labs.Select(o => new VisitLabBrief
            {
                Id = o.Id, Number = o.OrderNumber, Status = o.Status, OrderedAt = o.OrderedAt,
                TestNames = string.Join(", ", o.Items.OrderBy(i => i.Id).Select(i => i.TestName))
            }).ToList(),
            Prescription = rx is null ? null : new VisitRxBrief
            {
                Id = rx.Id, Number = rx.PrescriptionNumber, Status = rx.Status,
                Medicines = string.Join(", ", rx.Items.OrderBy(i => i.Id).Select(i => i.DrugName))
            },
            CanWritePrescription = isOwner && rx is null,
            CanEdit = isOwner && v.Status == VisitStatus.Draft,
            CanOrderLab = isOwner
        };
    }

    public async Task<PatientHistoryViewModel?> GetHistoryAsync(string? patientId, VisitHistoryFilter filter, string userId, string role)
    {
        if (role == Roles.Patient) patientId = userId;               // a patient can only ever read their own history
        else if (role != Roles.Doctor || string.IsNullOrEmpty(patientId)) return null;

        var banner = await BannerAsync(patientId!, null);
        if (string.IsNullOrEmpty(banner.Name)) return null;

        var visits = await _visits.HistoryAsync(patientId!, filter, role == Roles.Doctor ? userId : null);
        return new PatientHistoryViewModel
        {
            Patient = banner, Filter = filter, IsDoctorView = role == Roles.Doctor,
            Visits = visits.Select(v => new VisitListItem
            {
                Id = v.Id, Date = v.VisitDate, DoctorName = NameFormat.Doctor(v.Doctor?.FullName ?? "Doctor"), Specialty = v.Doctor?.Specialty,
                ChiefComplaint = v.ChiefComplaint, Diagnosis = v.Diagnosis, Status = v.Status
            }).ToList()
        };
    }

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
}
