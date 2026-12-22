using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Admin;

public class UsersModel(AppDb db, UserManager<AppUser> users, Accounts accounts, AuditLog audit,
    IAuthenticationSchemeProvider schemes, IEmailSender mail) : AppPage
{
    public List<(AppUser User, string Role)> Users { get; private set; } = [];
    public List<AuditEntry> Activity { get; private set; } = [];

    private bool _google;

    /// <summary>A Gmail address signs in with Google, once that is set up, so it is sent no password link.</summary>
    public bool UsesGoogle(string? address) => _google && address?.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) == true;

    private async Task CheckGoogleAsync() => _google = await schemes.GetSchemeAsync(GoogleSignIn.Scheme) is not null;

    private async Task LoadAsync()
    {
        await CheckGoogleAsync();
        var rows = await (from u in db.Users
                          join ur in db.UserRoles on u.Id equals ur.UserId
                          join r in db.Roles on ur.RoleId equals r.Id
                          orderby u.FullName
                          select new { u, r.Name }).ToListAsync();
        Users = [.. rows.Select(x => (x.u, x.Name!))];
        Activity = await db.Audit.OrderByDescending(a => a.Id).Take(30).ToListAsync();
    }

    public Task OnGetAsync() => LoadAsync();

    public async Task<IActionResult> OnPostAddAsync(string? name, string? email, string? role)
    {
        var ok = await TryAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email)) throw new RuleException("Name and email are needed.");
            if (role is not (Roles.Coordinator or Roles.Admin)) throw new RuleException("Choose coordinator or admin.");
            var user = await accounts.CreateAsync(name, email, null, role, password: null);
            await CheckGoogleAsync();
            if (UsesGoogle(user.Email))
                await mail.SendAsync(user.Email!, "Your MedTour account",
                    $"You have been added as {role}. Sign in with Google, using this address: {BaseUrl}/Account/StaffSignIn");
            else await accounts.SendPasswordLinkAsync(user, BaseUrl);
            await audit.AddAsync(User.ToActor().Name, $"Added {role} {user.Email}");
        });
        if (!ok) { await LoadAsync(); return Page(); }
        Notice = "User added and emailed.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(string id)
    {
        if (await users.FindByIdAsync(id) is not { } user) return NotFound();
        // An admin cannot lock themselves out.
        if (user.Id == User.ToActor().Id) Notice = "You cannot disable your own account.";
        else
        {
            await accounts.SetDisabledAsync(user, !user.Disabled);
            await audit.AddAsync(User.ToActor().Name, $"{(user.Disabled ? "Disabled" : "Enabled")} {user.Email}");
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostResetAsync(string id)
    {
        if (await users.FindByIdAsync(id) is not { } user || await users.IsInRoleAsync(user, Roles.Patient)) return NotFound();
        await CheckGoogleAsync();
        if (UsesGoogle(user.Email)) return NotFound();
        await accounts.SendPasswordLinkAsync(user, BaseUrl);
        await audit.AddAsync(User.ToActor().Name, $"Sent a password link to {user.Email}");
        Notice = "Link sent.";
        return RedirectToPage();
    }
}
