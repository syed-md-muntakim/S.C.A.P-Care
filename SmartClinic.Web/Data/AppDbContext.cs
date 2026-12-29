using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Data.Foundation;
using SmartClinic.Web.Models;
using SmartClinic.Web.Models.Foundation;

namespace SmartClinic.Web.Data;

public class AppDbContext : IdentityDbContext<ApplicationUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<MedicineStockMovement> MedicineStockMovements => Set<MedicineStockMovement>();

    // Sprint 1 Foundation (schedules + patient accounts)
    public DbSet<DoctorShift> DoctorShifts => Set<DoctorShift>();
    public DbSet<DoctorLeave> DoctorLeaves => Set<DoctorLeave>();
    public DbSet<PatientProfile> PatientProfiles => Set<PatientProfile>();

    // Sprint 1 #20 Bed & Cabin, Sprint 2 #2 Appointment Booking, #4 Queue and Token
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<BedAssignment> BedAssignments => Set<BedAssignment>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<QueueToken> QueueTokens => Set<QueueToken>();

    // Sprint 2 #11 Billing and Invoice
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();

    // Sprint 3: reminders, lab, EMR, online payments
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<LabTest> LabTests => Set<LabTest>();
    public DbSet<LabOrder> LabOrders => Set<LabOrder>();
    public DbSet<LabOrderItem> LabOrderItems => Set<LabOrderItem>();
    public DbSet<VisitRecord> VisitRecords => Set<VisitRecord>();
    public DbSet<Payment> Payments => Set<Payment>();

    // Sprint 4: feedback, e-prescription, lab result files, appointment change history
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<DrugInteraction> DrugInteractions => Set<DrugInteraction>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public DbSet<LabResultFile> LabResultFiles => Set<LabResultFile>();
    public DbSet<AppointmentChange> AppointmentChanges => Set<AppointmentChange>();

    // Other sprint entities will be added by their respective feature branches.

    // Sprint 1: DbSet<DoctorShift>, DbSet<Bed>, DbSet<Medicine> ...
    // Sprint 2: DbSet<Appointment>, DbSet<Token>, DbSet<Invoice> ...
    // Sprint 3: DbSet<VisitRecord>, DbSet<LabOrder>, DbSet<Payment> ...
    // Sprint 4: DbSet<Prescription>, DbSet<Feedback> ...

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<ApplicationUser>().HasIndex(u => u.Specialty);
        
        builder.Entity<Medicine>()
            .HasIndex(m => m.Name);

        builder.Entity<Medicine>()
            .HasIndex(m => new { m.IsDeleted, m.ExpiryDate });

        builder.Entity<Medicine>()
            .Property(m => m.UnitPrice)
            .HasPrecision(18, 2);

        builder.Entity<MedicineStockMovement>()
            .HasOne(m => m.Medicine)
            .WithMany(m => m.StockMovements)
            .HasForeignKey(m => m.MedicineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.ApplyConfiguration(new PatientProfileConfiguration());
        builder.ApplyConfiguration(new DoctorShiftConfiguration());
        builder.ApplyConfiguration(new DoctorLeaveConfiguration());

        builder.ApplyConfiguration(new BedConfiguration());
        builder.ApplyConfiguration(new BedAssignmentConfiguration());
        builder.ApplyConfiguration(new AppointmentConfiguration());
        builder.ApplyConfiguration(new QueueTokenConfiguration());
        builder.ApplyConfiguration(new InvoiceConfiguration());
        builder.ApplyConfiguration(new InvoiceItemConfiguration());

        builder.ApplyConfiguration(new NotificationLogConfiguration());
        builder.ApplyConfiguration(new FeedbackConfiguration());
        builder.ApplyConfiguration(new DrugInteractionConfiguration());
        builder.ApplyConfiguration(new PrescriptionConfiguration());
        builder.ApplyConfiguration(new PrescriptionItemConfiguration());
        builder.ApplyConfiguration(new LabResultFileConfiguration());
        builder.ApplyConfiguration(new AppointmentChangeConfiguration());
        builder.ApplyConfiguration(new LabTestConfiguration());
        builder.ApplyConfiguration(new LabOrderConfiguration());
        builder.ApplyConfiguration(new LabOrderItemConfiguration());
        builder.ApplyConfiguration(new VisitRecordConfiguration());
        builder.ApplyConfiguration(new PaymentConfiguration());
    }

    public override int SaveChanges() { Stamp(); return base.SaveChanges(); }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Stamp();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void Stamp()
    {
        foreach (var e in ChangeTracker.Entries<BaseEntity>())
        {
            if (e.State == EntityState.Added) e.Entity.CreatedAt = DateTime.UtcNow;
            else if (e.State == EntityState.Modified) e.Entity.UpdatedAt = DateTime.UtcNow;
        }
    }
}
