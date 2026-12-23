using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Data;

public class VisitRecordConfiguration : IEntityTypeConfiguration<VisitRecord>
{
    public void Configure(EntityTypeBuilder<VisitRecord> b)
    {
        b.ToTable("VisitRecords");
        b.Property(x => x.TemperatureC).HasPrecision(4, 1);
        b.Property(x => x.WeightKg).HasPrecision(5, 1);
        b.Property(x => x.HeightCm).HasPrecision(5, 1);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        // One EMR entry per appointment.
        b.HasIndex(x => x.AppointmentId).IsUnique().HasFilter("[AppointmentId] IS NOT NULL AND [IsDeleted] = 0")
            .HasDatabaseName("IX_VisitRecords_OnePerAppointment");
        b.HasIndex(x => new { x.PatientId, x.VisitDate });
        b.HasIndex(x => new { x.DoctorId, x.VisitDate });
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}
