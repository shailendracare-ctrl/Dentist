using System.Security.Claims;
using MedTour.Web.Data;
using Microsoft.AspNetCore.Identity;

namespace MedTour.Web.Services;

public class Accounts(UserManager<AppUser> users, IEmailSender email)
{
    public async Task<AppUser> CreateAsync(string fullName, string address, string? phone, string role, string? password)
    {
        var user = new AppUser { UserName = address.Trim(), Email = address.Trim(), FullName = fullName.Trim(), PhoneNumber = phone, LockoutEnabled = true };
        var result = password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password);
        if (result.Succeeded) result = await users.AddToRoleAsync(user, role);
        if (!result.Succeeded) throw new RuleException(string.Join(" ", result.Errors.Select(e => e.Description)));
        return user;
    }

    /// <summary>Emails a single-use link to choose a password. Used for invitations and forgotten passwords.</summary>
    public async Task SendPasswordLinkAsync(AppUser user, string baseUrl)
    {
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = $"{baseUrl}/Account/SetPassword?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(token)}";
        await email.SendAsync(user.Email!, "Set your MedTour password", $"Choose your password here: {link}");
    }

    /// <summary>A disabled user cannot sign in, and open sessions end at the next security-stamp check.</summary>
    public async Task SetDisabledAsync(AppUser user, bool disabled)
    {
        user.Disabled = disabled;
        await users.UpdateAsync(user);
        await users.UpdateSecurityStampAsync(user);
    }
}

public static class UserExtensions
{
    public static Actor ToActor(this ClaimsPrincipal p) =>
        new(p.FindFirstValue(ClaimTypes.NameIdentifier)!, p.Identity?.Name ?? "");
}
