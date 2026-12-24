using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Data;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("Payments");
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.ChargedAmount).HasPrecision(18, 2);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.Invoice).WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.StripeSessionId).IsUnique().HasFilter("[StripeSessionId] IS NOT NULL");
        b.HasIndex(x => x.ReceiptNumber).IsUnique().HasFilter("[ReceiptNumber] IS NOT NULL");
        b.HasIndex(x => new { x.InvoiceId, x.Status });
        b.HasIndex(x => new { x.PatientId, x.CreatedAt });
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}
