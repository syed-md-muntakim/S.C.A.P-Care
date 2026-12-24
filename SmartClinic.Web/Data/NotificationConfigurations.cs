using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Data;

public class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> b)
    {
        b.ToTable("NotificationLogs");
        b.HasOne(n => n.Appointment).WithMany().HasForeignKey(n => n.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        // One message per appointment, kind and channel: the worker can never double-send, even with two app instances.
        b.HasIndex(n => new { n.AppointmentId, n.Kind, n.Channel }).IsUnique()
            .HasDatabaseName("IX_NotificationLogs_OnePerKindChannel");
        b.HasIndex(n => new { n.Status, n.CreatedAt });
        b.HasQueryFilter(n => !n.IsDeleted);
    }
}
