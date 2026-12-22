using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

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
        if (config.GetValue<bool>("Seed:DemoTreatment")) await DemoTreatmentAsync(services);

        foreach (var u in config.GetSection("Seed:Users").GetChildren())
        {
            if (await users.FindByEmailAsync(u["Email"]!) is not null) continue;
            await accounts.CreateAsync(u["Name"]!, u["Email"]!, null, u["Role"]!, u["Password"]);
        }
    }

    /// <summary>Adds one sample treatment when none exists. Turn the setting off afterwards, or it returns once all are deleted.</summary>
    private static async Task DemoTreatmentAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDb>();
        if (await db.Treatments.AnyAsync()) return;
        db.Treatments.Add(new Treatment { Name = "Dental implants", Specialty = "Dentistry", Description = "Replacing missing teeth with fixed implants." });
        await db.SaveChangesAsync();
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
