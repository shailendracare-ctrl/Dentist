using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Account;

public class PatientSignInModel(UserManager<AppUser> users, SignInCodes codes, PendingSignIn pending) : AppPage
{
    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? email)
    {
        var user = await users.FindByEmailAsync(email?.Trim() ?? "");
        var mayUse = user is { Disabled: false } && await users.IsInRoleAsync(user, Roles.Patient) && !await users.IsLockedOutAsync(user);
        if (mayUse) await codes.SendAsync(user!);
        // The same next page either way, so nobody can find out who is a patient here.
        await pending.SetAsync(HttpContext, mayUse ? user!.Id : Guid.NewGuid().ToString());
        return RedirectToPage("Code");
    }
}
