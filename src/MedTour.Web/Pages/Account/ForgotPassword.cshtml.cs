using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Account;

public class ForgotPasswordModel(UserManager<AppUser> users, Accounts accounts) : AppPage
{
    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? email)
    {
        var user = await users.FindByEmailAsync(email?.Trim() ?? "");
        // Patients have no password, so there is nothing to reset for them.
        if (user is { Disabled: false } && await users.HasPasswordAsync(user))
            await accounts.SendPasswordLinkAsync(user, BaseUrl);
        Notice = "If that email belongs to a staff account, we have sent a link.";
        return RedirectToPage("StaffSignIn");
    }
}
