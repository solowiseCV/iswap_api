using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace ISwaps.Infrastructure.Identity;

public sealed class AdminRoleBootstrapper(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    ILogger<AdminRoleBootstrapper> logger)
{
    public async Task AssignConfiguredAdminAsync(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return;
        } 

        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            throw new InvalidOperationException(
                "The Admin role is missing. Apply the database migrations before configuring the bootstrap administrator.");
        }

        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            logger.LogWarning("No account matched the configured bootstrap administrator email.");
            return;
        }

        if (!user.EmailConfirmed)
        {
            logger.LogWarning("The configured bootstrap account must verify its email before it can receive the Admin role.");
            return;
        }

        if (await userManager.IsInRoleAsync(user, "Admin"))
        {
            return;
        }

        var result = await userManager.AddToRoleAsync(user, "Admin");
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not assign the configured account to the Admin role: {string.Join("; ", result.Errors.Select(error => error.Code))}");
        }

        logger.LogInformation("The configured bootstrap account was assigned the Admin role.");
    }
}
