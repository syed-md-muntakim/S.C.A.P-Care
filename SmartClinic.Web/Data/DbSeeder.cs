using Microsoft.AspNetCore.Identity;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Data;

public static class DbSeeder
{
    /// <summary>
    /// Creates the roles and the administrator. The admin password is NOT in the code or in appsettings.json: set it as a secret
    /// (user-secrets on your PC, an environment variable on the server): SeedAdmin__Password. Optional: SeedAdmin__UserId (default "admin"),
    /// SeedAdmin__Email. If the admin already exists it is repaired (role, approved, active, unlocked). Set SeedAdmin__ResetPassword=true
    /// for one start to replace a forgotten password with the one in SeedAdmin__Password.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider sp, IConfiguration cfg)
    {
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");
        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var r in Roles.All)
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        var adminId = string.IsNullOrWhiteSpace(cfg["SeedAdmin:UserId"]) ? "admin" : cfg["SeedAdmin:UserId"]!.Trim();
        var password = cfg["SeedAdmin:Password"];
        var admin = await users.FindByNameAsync(adminId);

        if (admin is null)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                log.LogWarning("No administrator exists and SeedAdmin:Password is not set, so none was created. Set it with: dotnet user-secrets set \"SeedAdmin:Password\" \"YourPassword1\" (or the environment variable SeedAdmin__Password on the server) and start again.");
                return;
            }
            admin = new ApplicationUser
            {
                UserName = adminId,
                Email = string.IsNullOrWhiteSpace(cfg["SeedAdmin:Email"]) ? "admin@smartclinic.local" : cfg["SeedAdmin:Email"]!.Trim(),
                EmailConfirmed = true,
                FullName = "System Administrator",
                IsApproved = true
            };
            var created = await users.CreateAsync(admin, password);
            if (!created.Succeeded)
            {
                log.LogError("The administrator could not be created: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
                return;
            }
            log.LogInformation("Administrator \"{AdminId}\" created.", adminId);
        }

        // repair an admin that cannot sign in
        var changed = false;
        if (!admin.IsApproved) { admin.IsApproved = true; changed = true; }
        if (!admin.IsActive) { admin.IsActive = true; changed = true; }
        if (!admin.EmailConfirmed) { admin.EmailConfirmed = true; changed = true; }
        if (changed) await users.UpdateAsync(admin);
        if (!await users.IsInRoleAsync(admin, Roles.Admin)) await users.AddToRoleAsync(admin, Roles.Admin);
        if (await users.IsLockedOutAsync(admin)) await users.SetLockoutEndDateAsync(admin, null);
        await users.ResetAccessFailedCountAsync(admin);

        if (cfg.GetValue<bool>("SeedAdmin:ResetPassword") && !string.IsNullOrWhiteSpace(password))
        {
            var token = await users.GeneratePasswordResetTokenAsync(admin);
            var reset = await users.ResetPasswordAsync(admin, token, password);
            if (reset.Succeeded) log.LogWarning("The administrator password was reset from SeedAdmin:Password. Remove SeedAdmin:ResetPassword now.");
            else log.LogError("The administrator password could not be reset: {Errors}", string.Join("; ", reset.Errors.Select(e => e.Description)));
        }
    }
}
