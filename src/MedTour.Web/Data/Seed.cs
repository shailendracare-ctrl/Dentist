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
        if (config.GetValue<bool>("Seed:DemoVideo")) await DemoVideoAsync(services);

        foreach (var u in config.GetSection("Seed:Users").GetChildren())
        {
            if (await users.FindByEmailAsync(u["Email"]!) is not null) continue;
            await accounts.CreateAsync(u["Name"]!, u["Email"]!, null, u["Role"]!, u["Password"]);
        }
    }

    /// <summary>Puts the sample clip on a new site. The admin replaces or removes it under Site content.</summary>
    private static async Task DemoVideoAsync(IServiceProvider services)
    {
        var site = services.GetRequiredService<SiteContent>();
        var file = Path.Combine(services.GetRequiredService<IWebHostEnvironment>().WebRootPath, "demo", "intro.webm");
        if (await site.VideoChosenAsync() || !File.Exists(file)) return;
        await using var content = File.OpenRead(file);
        var (name, type) = await services.GetRequiredService<DocumentStore>().SaveVideoAsync(content, content.Length, content.Length);
        await site.SetVideoAsync(name, type);
    }
}
