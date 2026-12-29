using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services.Foundation;
using SmartClinic.Web.ViewModels;

namespace SmartClinic.Web.Services;

public interface ILabResultService
{
    Task<LabResultsView?> GetViewAsync(int orderId, string userId, string role);
    Task<LabResultFormViewModel?> GetFormAsync(int orderId);
    Task<ServiceResult> SaveAsync(LabResultFormViewModel model, string userId);
    Task<ServiceResult> ReleaseAsync(int orderId, string? comment, string userId, string role);
    Task<(LabResultFile? File, string? Error)> GetFileAsync(int fileId, string userId, string role);
    Task<ServiceResult> DeleteFileAsync(int fileId);
}

/// <summary>
/// Sprint 4 #17 result upload workflow: Ordered -> SampleCollected -> (admin/lab enters values and files) ResultsUploaded
/// -> (ordering doctor reviews and releases) Completed. The patient sees results only after release.
/// </summary>
public class LabResultService : ILabResultService
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxFiles = 5;
    private const string Stale = "This order was changed by someone else. Please reload and try again.";

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png"
    };

    private readonly ILabRepository _lab;
    private readonly ILabResultRepository _files;
    private readonly UserManager<ApplicationUser> _users;
    private readonly INotificationMailer _mail;

    public LabResultService(ILabRepository lab, ILabResultRepository files, UserManager<ApplicationUser> users, INotificationMailer mail)
    {
        _lab = lab; _files = files; _users = users; _mail = mail;
    }

    // ------------------------------------------------------------------ read
    public async Task<LabResultsView?> GetViewAsync(int orderId, string userId, string role)
    {
        var o = await _lab.GetOrderAsync(orderId, track: false);
        if (o is null || !CanSee(o, userId, role)) return null;

        var released = o.Status == LabOrderStatus.Completed;
        var visible = role == Roles.Patient ? released : o.Status is LabOrderStatus.ResultsUploaded or LabOrderStatus.Completed;
        var view = new LabResultsView
        {
            OrderId = o.Id, Status = o.Status, Visible = visible, UploadedAt = o.ResultsUploadedAt, ReleasedAt = o.ReleasedAt,
            DoctorComment = role == Roles.Patient && !released ? null : o.DoctorComment,
            CanEnter = role == Roles.Admin && o.Status is LabOrderStatus.SampleCollected or LabOrderStatus.ResultsUploaded,
            CanRelease = o.Status == LabOrderStatus.ResultsUploaded && CanRelease(o, userId, role)
        };
        if (!visible) return view;

        view.Lines = o.Items.OrderBy(i => i.Id).Select(ToInput).ToList();
        view.Files = (await _files.FilesAsync(o.Id)).Select(f => new LabResultFileInfo { Id = f.Id, FileName = f.FileName, SizeBytes = f.SizeBytes }).ToList();
        return view;
    }

    public async Task<LabResultFormViewModel?> GetFormAsync(int orderId)
    {
        var o = await _lab.GetOrderAsync(orderId, track: false);
        if (o is null || o.Status is not (LabOrderStatus.SampleCollected or LabOrderStatus.ResultsUploaded)) return null;

        return new LabResultFormViewModel
        {
            OrderId = o.Id, Number = o.OrderNumber, PatientName = o.Patient?.FullName, IsUpdate = o.Status == LabOrderStatus.ResultsUploaded,
            Lines = o.Items.OrderBy(i => i.Id).Select(ToInput).ToList(),
            Files = (await _files.FilesAsync(o.Id)).Select(f => new LabResultFileInfo { Id = f.Id, FileName = f.FileName, SizeBytes = f.SizeBytes }).ToList()
        };
    }

    // ------------------------------------------------------------------ admin: enter values + files
    public async Task<ServiceResult> SaveAsync(LabResultFormViewModel m, string userId)
    {
        var o = await _lab.GetOrderAsync(m.OrderId, track: true);
        if (o is null) return ServiceResult.Fail("Order not found.");
        if (o.Status is not (LabOrderStatus.SampleCollected or LabOrderStatus.ResultsUploaded))
            return ServiceResult.Fail("Results can only be entered after the sample is collected and before they are released.");

        // validate the new files first
        var uploads = new List<LabResultFile>();
        foreach (var f in (m.NewFiles ?? new()).Where(f => f is { Length: > 0 }))
        {
            var ext = Path.GetExtension(f.FileName);
            if (!Types.TryGetValue(ext, out var contentType)) return ServiceResult.Fail($"\"{f.FileName}\": only PDF, JPG and PNG files are accepted.");
            if (f.Length > MaxFileBytes) return ServiceResult.Fail($"\"{f.FileName}\" is larger than 5 MB.");

            using var ms = new MemoryStream();
            await f.CopyToAsync(ms);
            var bytes = ms.ToArray();
            if (!LooksLike(ext, bytes)) return ServiceResult.Fail($"\"{f.FileName}\" is not a valid {ext.TrimStart('.').ToUpperInvariant()} file.");

            uploads.Add(new LabResultFile
            {
                LabOrderId = o.Id, FileName = SafeName(f.FileName), ContentType = contentType, SizeBytes = bytes.Length, Content = bytes, UploadedById = userId
            });
        }
        var existing = await _files.FilesAsync(o.Id);
        if (existing.Count + uploads.Count > MaxFiles) return ServiceResult.Fail($"An order can have at most {MaxFiles} files.");

        var lines = m.Lines ?? new();
        foreach (var item in o.Items)
        {
            var input = lines.FirstOrDefault(l => l.ItemId == item.Id);
            if (input is null) continue;
            item.ResultValue = Clean(input.ResultValue); item.ResultUnit = Clean(input.ResultUnit);
            item.ReferenceRange = Clean(input.ReferenceRange); item.ResultRemarks = Clean(input.ResultRemarks);
            item.ResultFlag = input.ResultFlag != LabResultFlag.None ? input.ResultFlag : AutoFlag(item.ResultValue, item.ReferenceRange);
        }

        var hasFile = existing.Count + uploads.Count > 0;
        if (!hasFile && o.Items.Any(i => string.IsNullOrWhiteSpace(i.ResultValue)))
            return ServiceResult.Fail("Enter a value for every test, or attach the lab report file.");

        foreach (var u in uploads) _files.AddFile(u);

        var first = o.Status == LabOrderStatus.SampleCollected;
        o.Status = LabOrderStatus.ResultsUploaded;
        o.ResultsUploadedAt = ClinicTime.Now; o.ResultsUploadedById = userId;

        try { await _lab.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }

        if (first && o.DoctorId is not null)
        {
            var doctor = o.Doctor ?? await _users.FindByIdAsync(o.DoctorId);
            await _mail.TrySendAsync(doctor?.Email, $"Lab results ready for review - {o.OrderNumber}",
                $"<p>The results of lab order <strong>{o.OrderNumber}</strong> for {System.Net.WebUtility.HtmlEncode(o.Patient?.FullName ?? "your patient")} are ready. Please review and release them to the patient.</p>");
        }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ doctor: review and release
    public async Task<ServiceResult> ReleaseAsync(int orderId, string? comment, string userId, string role)
    {
        var o = await _lab.GetOrderAsync(orderId, track: true);
        if (o is null || !CanSee(o, userId, role)) return ServiceResult.Fail("Order not found.");
        if (o.Status != LabOrderStatus.ResultsUploaded) return ServiceResult.Fail("Only results that are waiting for review can be released.");
        if (!CanRelease(o, userId, role)) return ServiceResult.Fail("Only the ordering doctor can release these results.");

        o.Status = LabOrderStatus.Completed; o.ReleasedAt = ClinicTime.Now; o.ReviewedById = userId;
        o.DoctorComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim()[..Math.Min(comment.Trim().Length, 1000)];

        try { await _lab.SaveAsync(); }
        catch (DbUpdateException) { return ServiceResult.Fail(Stale); }

        await _mail.TrySendAsync(o.Patient?.Email, $"Your lab results are ready - {o.OrderNumber}",
            $"<p>Hello {System.Net.WebUtility.HtmlEncode(o.Patient?.FullName ?? "")},</p><p>The results of your lab order <strong>{o.OrderNumber}</strong> are ready. Sign in to Smart Clinic and open My Lab Orders to see them.</p>");
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ files
    public async Task<(LabResultFile? File, string? Error)> GetFileAsync(int fileId, string userId, string role)
    {
        var f = await _files.GetFileAsync(fileId, track: false);
        if (f is null) return (null, "File not found.");
        var o = await _lab.GetOrderAsync(f.LabOrderId, track: false);
        if (o is null || !CanSee(o, userId, role)) return (null, "File not found.");
        if (role == Roles.Patient && o.Status != LabOrderStatus.Completed) return (null, "The results have not been released yet.");
        if (o.Status is LabOrderStatus.Ordered or LabOrderStatus.SampleCollected or LabOrderStatus.Cancelled && role != Roles.Admin) return (null, "File not found.");
        return (f, null);
    }

    public async Task<ServiceResult> DeleteFileAsync(int fileId)
    {
        var f = await _files.GetFileAsync(fileId, track: true);
        if (f is null) return ServiceResult.Fail("File not found.");
        var o = await _lab.GetOrderAsync(f.LabOrderId, track: false);
        if (o is null || o.Status is not (LabOrderStatus.SampleCollected or LabOrderStatus.ResultsUploaded))
            return ServiceResult.Fail("Files of released results cannot be removed.");
        _files.RemoveFile(f);
        await _files.SaveAsync();
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ helpers
    private static bool CanSee(LabOrder o, string userId, string role) =>
        role == Roles.Admin || (role == Roles.Doctor && o.DoctorId == userId) || (role == Roles.Patient && o.PatientId == userId);

    /// <summary>The ordering doctor reviews. Orders placed by the front desk (no doctor) are released by the admin.</summary>
    private static bool CanRelease(LabOrder o, string userId, string role) =>
        (role == Roles.Doctor && o.DoctorId == userId) || (role == Roles.Admin && o.DoctorId is null);

    private static LabResultLineInput ToInput(LabOrderItem i) => new()
    {
        ItemId = i.Id, TestCode = i.TestCode, TestName = i.TestName, ResultValue = i.ResultValue, ResultUnit = i.ResultUnit,
        ReferenceRange = i.ReferenceRange, ResultFlag = i.ResultFlag, ResultRemarks = i.ResultRemarks
    };

    private static readonly Regex Range = new(@"^\s*(-?\d+(?:\.\d+)?)\s*[-–]\s*(-?\d+(?:\.\d+)?)\s*$", RegexOptions.Compiled);

    /// <summary>When the value is a number and the range looks like "70-100", the flag is set automatically.</summary>
    private static LabResultFlag AutoFlag(string? value, string? range)
    {
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(range)) return LabResultFlag.None;
        var m = Range.Match(range);
        if (!m.Success || !decimal.TryParse(value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return LabResultFlag.None;
        var lo = decimal.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var hi = decimal.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        return v < lo ? LabResultFlag.Low : v > hi ? LabResultFlag.High : LabResultFlag.Normal;
    }

    private static bool LooksLike(string ext, byte[] b)
    {
        if (b.Length < 8) return false;
        return ext.ToLowerInvariant() switch
        {
            ".pdf" => b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46,
            ".png" => b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
            _ => b[0] == 0xFF && b[1] == 0xD8
        };
    }

    private static string SafeName(string name)
    {
        var n = Path.GetFileName(name);
        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        return n.Length <= 200 ? n : n[^200..];
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
