using CampusTix.Shared;
using Microsoft.AspNetCore.Identity;

namespace CampusTix.Web.Data;

/// <summary>
/// Creates the Admin/Member roles and, if configured, the first admin account.
/// The admin's email and password come from configuration (user-secrets locally,
/// Key Vault in Azure) — never from source code:
///   Seed:AdminEmail, Seed:AdminPassword
/// Everyone else registers through the app and becomes a Member.
/// </summary>
public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Admin, Roles.Member })
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));

        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("No Seed:AdminEmail / Seed:AdminPassword configured; skipping admin bootstrap.");
            return;
        }

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.FindByEmailAsync(email) is not null) return;

        var admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = "Administrator" };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded)
            throw new InvalidOperationException($"Could not create the admin account: {string.Join("; ", result.Errors.Select(e => e.Description))}");
        await users.AddToRoleAsync(admin, Roles.Admin);
    }
}
