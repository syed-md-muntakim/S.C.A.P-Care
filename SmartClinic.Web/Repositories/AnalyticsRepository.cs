using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Repositories;

public sealed record AnApptRow(string DoctorId, DateOnly Date, TimeOnly Start, AppointmentStatus Status, ConsultationMode Mode);
public sealed record AnPaidRow(string? DoctorId, DateTime PaidAt, decimal Amount, string? Method);

/// <summary>Sprint 4 #18: small read-only projections for the analytics page. The service does the counting in memory.</summary>
public interface IAnalyticsRepository
{
    Task<List<AnApptRow>> AppointmentsAsync(DateOnly from, DateOnly to, string? doctorId);
    Task<List<AnPaidRow>> PaidInvoicesAsync(DateOnly from, DateOnly to, string? doctorId);
    Task<decimal> OutstandingAsync(string? doctorId);
    Task<int> NewPatientsAsync(DateOnly from, DateOnly to);
    Task<int> LabOrderCountAsync(DateOnly from, DateOnly to, string? doctorId);
    Task<List<string>> LabTestNamesAsync(DateOnly from, DateOnly to, string? doctorId);
    Task<int> PrescriptionCountAsync(DateOnly from, DateOnly to, string? doctorId);
    Task<List<string>> DiagnosesAsync(DateOnly from, DateOnly to, string? doctorId);
    Task<List<(string DoctorId, int Rating)>> RatingsAsync(DateOnly from, DateOnly to, string? doctorId);
    Task<Dictionary<string, (string Name, string? Specialty)>> DoctorsAsync(IEnumerable<string> ids);
}

public class AnalyticsRepository : IAnalyticsRepository
{
    private readonly AppDbContext _db;
    public AnalyticsRepository(AppDbContext db) => _db = db;

    private static DateTime Start(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);
    private static DateTime EndExclusive(DateOnly d) => d.AddDays(1).ToDateTime(TimeOnly.MinValue);

    public async Task<List<AnApptRow>> AppointmentsAsync(DateOnly from, DateOnly to, string? doctorId)
    {
        var q = _db.Appointments.AsNoTracking().Where(a => a.AppointmentDate >= from && a.AppointmentDate <= to);
        if (doctorId is not null) q = q.Where(a => a.DoctorId == doctorId);
        var rows = await q.Select(a => new { a.DoctorId, a.AppointmentDate, a.StartTime, a.Status, a.Mode }).ToListAsync();
        return rows.Select(a => new AnApptRow(a.DoctorId, a.AppointmentDate, a.StartTime, a.Status, a.Mode)).ToList();
    }

    public async Task<List<AnPaidRow>> PaidInvoicesAsync(DateOnly from, DateOnly to, string? doctorId)
    {
        var f = Start(from); var t = EndExclusive(to);
        var q = _db.Invoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.Paid && i.PaidAt != null && i.PaidAt >= f && i.PaidAt < t);
        if (doctorId is not null) q = q.Where(i => i.DoctorId == doctorId);
        var rows = await q.Select(i => new { i.DoctorId, i.PaidAt, i.TotalPayable, i.PaymentMethod }).ToListAsync();
        return rows.Select(i => new AnPaidRow(i.DoctorId, i.PaidAt!.Value, i.TotalPayable, i.PaymentMethod)).ToList();
    }

    public async Task<decimal> OutstandingAsync(string? doctorId)
    {
        var q = _db.Invoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.Unpaid);
        if (doctorId is not null) q = q.Where(i => i.DoctorId == doctorId);
        return await q.SumAsync(i => (decimal?)i.TotalPayable) ?? 0m;
    }

    public Task<int> NewPatientsAsync(DateOnly from, DateOnly to)
    {
        var f = ClinicTime.ToUtc(Start(from)); var t = ClinicTime.ToUtc(EndExclusive(to));
        return _db.PatientProfiles.AsNoTracking().CountAsync(p => p.CreatedAt >= f && p.CreatedAt < t);
    }

    public Task<int> LabOrderCountAsync(DateOnly from, DateOnly to, string? doctorId)
    {
        var f = Start(from); var t = EndExclusive(to);
        var q = _db.LabOrders.AsNoTracking().Where(o => o.OrderedAt >= f && o.OrderedAt < t && o.Status != LabOrderStatus.Cancelled);
        if (doctorId is not null) q = q.Where(o => o.DoctorId == doctorId);
        return q.CountAsync();
    }

    public Task<List<string>> LabTestNamesAsync(DateOnly from, DateOnly to, string? doctorId)
    {
        var f = Start(from); var t = EndExclusive(to);
        var q = _db.LabOrderItems.AsNoTracking().Where(i => i.LabOrder!.OrderedAt >= f && i.LabOrder.OrderedAt < t && i.LabOrder.Status != LabOrderStatus.Cancelled);
        if (doctorId is not null) q = q.Where(i => i.LabOrder!.DoctorId == doctorId);
        return q.Select(i => i.TestName).ToListAsync();
    }

    public Task<int> PrescriptionCountAsync(DateOnly from, DateOnly to, string? doctorId)
    {
        var q = _db.Prescriptions.AsNoTracking().Where(p => p.Status == PrescriptionStatus.Issued && p.IssuedDate >= from && p.IssuedDate <= to);
        if (doctorId is not null) q = q.Where(p => p.DoctorId == doctorId);
        return q.CountAsync();
    }

    public Task<List<string>> DiagnosesAsync(DateOnly from, DateOnly to, string? doctorId)
    {
        var q = _db.VisitRecords.AsNoTracking().Where(v => v.Status == VisitStatus.Finalized && v.VisitDate >= from && v.VisitDate <= to && v.Diagnosis != null && v.Diagnosis != "");
        if (doctorId is not null) q = q.Where(v => v.DoctorId == doctorId);
        return q.Select(v => v.Diagnosis!).ToListAsync();
    }

    public async Task<List<(string DoctorId, int Rating)>> RatingsAsync(DateOnly from, DateOnly to, string? doctorId)
    {
        var f = ClinicTime.ToUtc(Start(from)); var t = ClinicTime.ToUtc(EndExclusive(to));
        var q = _db.Feedbacks.AsNoTracking().Where(x => !x.IsHidden && x.CreatedAt >= f && x.CreatedAt < t);
        if (doctorId is not null) q = q.Where(x => x.DoctorId == doctorId);
        var rows = await q.Select(x => new { x.DoctorId, x.Rating }).ToListAsync();
        return rows.Select(x => (x.DoctorId, x.Rating)).ToList();
    }

    public async Task<Dictionary<string, (string Name, string? Specialty)>> DoctorsAsync(IEnumerable<string> ids)
    {
        var list = ids.Distinct().ToList();
        var rows = await _db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).Select(u => new { u.Id, u.FullName, u.Specialty }).ToListAsync();
        return rows.ToDictionary(u => u.Id, u => (u.FullName, u.Specialty));
    }
}
