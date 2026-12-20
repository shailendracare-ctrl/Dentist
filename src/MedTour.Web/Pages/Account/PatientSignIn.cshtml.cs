using System.ComponentModel.DataAnnotations;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace MedTour.Web.Pages.Account;

public class PatientSignInModel(UserManager<AppUser> users, SignInCodes codes, PendingSignIn pending, IEmailSender mail,
    BusinessSettings settings, IMemoryCache cache) : AppPage
{
    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? email)
    {
        var address = email?.Trim() ?? "";
        var user = await users.FindByEmailAsync(address);
        if (user is null) await InviteAsync(address);
        var mayUse = user is { Disabled: false } && await users.IsInRoleAsync(user, Roles.Patient) && !await users.IsLockedOutAsync(user);
        if (mayUse) await codes.SendAsync(user!);
        // The same next page either way, so nobody can find out who is a patient here.
        await pending.SetAsync(HttpContext, mayUse ? user!.Id : Guid.NewGuid().ToString());
        return RedirectToPage("Code");
    }

    /// <summary>Someone new gets the way in by email, so the screen still says nothing about who is a patient.</summary>
    private async Task InviteAsync(string address)
    {
        if (address.Length > 200 || !new EmailAddressAttribute().IsValid(address)) return;
        // One such email to an address per code lifetime, whoever is asking.
        var key = "invite:" + address.ToUpperInvariant();
        if (cache.TryGetValue(key, out _)) return;
        cache.Set(key, true, TimeSpan.FromMinutes(await settings.GetAsync(BusinessSettings.CodeMinutes)));
        await mail.SendAsync(address, "Start your MedTour application",
            $"There is no application for this email address yet. Send your enquiry here: {BaseUrl}/Enquiry\n" +
            "If you did not ask to sign in, you can ignore this email.");
    }
}
