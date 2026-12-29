using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Data;

public class FeedbackConfiguration : IEntityTypeConfiguration<Feedback>
{
    public void Configure(EntityTypeBuilder<Feedback> b)
    {
        b.ToTable("Feedbacks");
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.AppointmentId).IsUnique().HasFilter("[IsDeleted] = 0");     // one review per appointment
        b.HasIndex(x => new { x.DoctorId, x.Rating });
        b.HasIndex(x => x.PatientId);
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class DrugInteractionConfiguration : IEntityTypeConfiguration<DrugInteraction>
{
    public void Configure(EntityTypeBuilder<DrugInteraction> b)
    {
        b.ToTable("DrugInteractions");
        b.HasIndex(x => new { x.IsActive, x.Severity });
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class PrescriptionConfiguration : IEntityTypeConfiguration<Prescription>
{
    public void Configure(EntityTypeBuilder<Prescription> b)
    {
        b.ToTable("Prescriptions");
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.VisitRecord).WithMany().HasForeignKey(x => x.VisitRecordId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.PrescriptionNumber).IsUnique();
        // one live (not cancelled) prescription per visit. Cancelled = 2.
        b.HasIndex(x => x.VisitRecordId).IsUnique().HasFilter("[IsDeleted] = 0 AND [Status] <> 2");
        b.HasIndex(x => new { x.PatientId, x.IssuedDate });
        b.HasIndex(x => new { x.DoctorId, x.IssuedDate });
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class PrescriptionItemConfiguration : IEntityTypeConfiguration<PrescriptionItem>
{
    public void Configure(EntityTypeBuilder<PrescriptionItem> b)
    {
        b.ToTable("PrescriptionItems");
        b.HasOne(x => x.Prescription).WithMany(p => p.Items).HasForeignKey(x => x.PrescriptionId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Medicine).WithMany().HasForeignKey(x => x.MedicineId).OnDelete(DeleteBehavior.Restrict);
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class LabResultFileConfiguration : IEntityTypeConfiguration<LabResultFile>
{
    public void Configure(EntityTypeBuilder<LabResultFile> b)
    {
        b.ToTable("LabResultFiles");
        b.Property(x => x.Content).IsRequired();
        b.HasOne(x => x.LabOrder).WithMany().HasForeignKey(x => x.LabOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.LabOrderId);
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class AppointmentChangeConfiguration : IEntityTypeConfiguration<AppointmentChange>
{
    public void Configure(EntityTypeBuilder<AppointmentChange> b)
    {
        b.ToTable("AppointmentChanges");
        b.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.AppointmentId);
        b.HasIndex(x => new { x.Kind, x.CreatedAt });
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}
