using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;

namespace MedTour.Web.Data;

public static class Seed
{
    /// <summary>Creates the roles, and the accounts listed under Seed:Users when they don't exist yet.</summary>
    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var users = services.GetRequiredService<UserManager<AppUser>>();
        var accounts = services.GetRequiredService<Accounts>();
        foreach (var u in config.GetSection("Seed:Users").GetChildren())
        {
            if (await users.FindByEmailAsync(u["Email"]!) is not null) continue;
            await accounts.CreateAsync(u["Name"]!, u["Email"]!, null, u["Role"]!, u["Password"]);
        }
    }
}
