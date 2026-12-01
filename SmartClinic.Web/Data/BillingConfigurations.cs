using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Data;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> b)
    {
        b.ToTable("Invoices");
        foreach (var p in new[] { nameof(Invoice.DiscountValue), nameof(Invoice.InsuranceCoveragePercent), nameof(Invoice.InsuranceCoverageLimit),
                                  nameof(Invoice.Subtotal), nameof(Invoice.DiscountAmount), nameof(Invoice.InsuranceAmount), nameof(Invoice.TotalPayable) })
            b.Property(p).HasPrecision(18, 2);

        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => x.InvoiceNumber).IsUnique();
        // One live invoice per appointment (a cancelled invoice frees the appointment for a new one).
        b.HasIndex(x => x.AppointmentId).IsUnique()
            .HasFilter("[AppointmentId] IS NOT NULL AND [IsDeleted] = 0 AND [Status] <> 2")
            .HasDatabaseName("IX_Invoices_OneLivePerAppointment");
        b.HasIndex(x => new { x.PatientId, x.IssueDate });
        b.HasIndex(x => x.Status);
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}

public class InvoiceItemConfiguration : IEntityTypeConfiguration<InvoiceItem>
{
    public void Configure(EntityTypeBuilder<InvoiceItem> b)
    {
        b.ToTable("InvoiceItems");
        b.Property(x => x.UnitPrice).HasPrecision(18, 2);
        b.HasOne(x => x.Invoice).WithMany(i => i.Items).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}
