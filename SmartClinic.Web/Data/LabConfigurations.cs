using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Data;

public class LabTestConfiguration : IEntityTypeConfiguration<LabTest>
{
    public void Configure(EntityTypeBuilder<LabTest> b)
    {
        b.ToTable("LabTests");
        b.Property(x => x.Price).HasPrecision(18, 2);
        b.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        b.HasIndex(x => new { x.Category, x.IsActive });
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class LabOrderConfiguration : IEntityTypeConfiguration<LabOrder>
{
    public void Configure(EntityTypeBuilder<LabOrder> b)
    {
        b.ToTable("LabOrders");
        b.Property(x => x.TotalAmount).HasPrecision(18, 2);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.VisitRecord).WithMany().HasForeignKey(x => x.VisitRecordId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.OrderNumber).IsUnique();
        b.HasIndex(x => new { x.PatientId, x.OrderedAt });
        b.HasIndex(x => new { x.DoctorId, x.OrderedAt });
        b.HasIndex(x => x.Status);
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class LabOrderItemConfiguration : IEntityTypeConfiguration<LabOrderItem>
{
    public void Configure(EntityTypeBuilder<LabOrderItem> b)
    {
        b.ToTable("LabOrderItems");
        b.Property(x => x.Price).HasPrecision(18, 2);
        b.HasOne(x => x.LabOrder).WithMany(o => o.Items).HasForeignKey(x => x.LabOrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.LabTest).WithMany().HasForeignKey(x => x.LabTestId).OnDelete(DeleteBehavior.Restrict);
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}
