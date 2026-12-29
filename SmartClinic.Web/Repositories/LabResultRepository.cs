using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Data;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Repositories;

public interface ILabResultRepository
{
    /// <summary>File details without the file content.</summary>
    Task<List<LabResultFile>> FilesAsync(int orderId);
    Task<LabResultFile?> GetFileAsync(int fileId, bool track);
    void AddFile(LabResultFile file);
    void RemoveFile(LabResultFile file);
    Task SaveAsync();
}

public class LabResultRepository : ILabResultRepository
{
    private readonly AppDbContext _db;
    public LabResultRepository(AppDbContext db) => _db = db;

    public Task<List<LabResultFile>> FilesAsync(int orderId) =>
        _db.LabResultFiles.AsNoTracking().Where(f => f.LabOrderId == orderId).OrderBy(f => f.Id)
            .Select(f => new LabResultFile { Id = f.Id, LabOrderId = f.LabOrderId, FileName = f.FileName, ContentType = f.ContentType, SizeBytes = f.SizeBytes })
            .ToListAsync();

    public Task<LabResultFile?> GetFileAsync(int fileId, bool track) =>
        track ? _db.LabResultFiles.FirstOrDefaultAsync(f => f.Id == fileId) : _db.LabResultFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId);

    public void AddFile(LabResultFile file) => _db.LabResultFiles.Add(file);
    public void RemoveFile(LabResultFile file) => _db.LabResultFiles.Remove(file);
    public Task SaveAsync() => _db.SaveChangesAsync();
}
