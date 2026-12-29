using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Data;
using SmartClinic.Web.Hubs;
using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;
using SmartClinic.Web.Services;
using SmartClinic.Web.Services.Foundation;

var builder = WebApplication.CreateBuilder(args);

// SQL Server. The connection string comes from user secrets / environment variables (see README setup), never from the repo.
// Retry + longer timeout because the database (MonsterASP.NET) is a remote server, not LocalDB.
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => { sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(5), null); sql.CommandTimeout(60); }));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
{
    o.Password.RequiredLength = 6;
    o.Password.RequireDigit = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireUppercase = false;
    o.Password.RequireNonAlphanumeric = false;
    o.User.RequireUniqueEmail = true;
    o.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._";
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});

builder.Services.AddScoped<IDoctorSearchService, DoctorSearchService>(); // Sprint 1 #14

// Sprint 1: Medicine inventory (repository + service layers).
builder.Services.AddScoped<IMedicineRepository, MedicineRepository>();
builder.Services.AddScoped<IMedicineInventoryService, MedicineInventoryService>();

// Sprint 1: schedules, patient accounts, admin doctor/patient management.
builder.Services.AddFoundationFeatures();

// Sprint 1 #20 Bed & Cabin, Sprint 2 #2 Appointment Booking, #4 Queue and Token (adds SignalR too).
builder.Services.AddClinicOperations();

// Sprint 3 #7 Telemedicine, #13 Reminders, #9 Lab tests, #12 Online payment, #5 EMR.
builder.Services.AddClinicalCare(builder.Configuration);
builder.Services.AddInsights(builder.Configuration);       // Sprint 4

builder.Services.AddControllersWithViews();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
    {
        try { await db.Database.MigrateAsync(); }
        catch (Exception ex)
        {
            app.Logger.LogCritical(ex, "Could not connect to / migrate the database. Check ConnectionStrings:DefaultConnection (server, database, user, password), that remote access is enabled on the host, and that TrustServerCertificate=True is in the string.");
            throw;
        }
    }
    await DbSeeder.SeedAsync(scope.ServiceProvider, app.Configuration);
    await LabCatalogSeeder.SeedAsync(scope.ServiceProvider); // lab test catalog (master data, every environment)
    await DrugInteractionSeeder.SeedAsync(scope.ServiceProvider); // Sprint 4: starting drug interaction rules (only when the table is empty)

    if (app.Environment.IsDevelopment())
    {
        await DevDoctorSeeder.SeedAsync(scope.ServiceProvider); // sample doctors for testing #14
        await DevBedSeeder.SeedAsync(scope.ServiceProvider);    // sample beds & cabins for testing #20
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapHub<QueueHub>("/hubs/queue");

app.Run();
