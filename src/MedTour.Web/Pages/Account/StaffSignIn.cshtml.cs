using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Account;

public class StaffSignInModel(UserManager<AppUser> users, SignInCodes codes, PendingSignIn pending) : AppPage
{
    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? email, string? password)
    {
        var user = await users.FindByEmailAsync(email?.Trim() ?? "");
        if (user is { Disabled: false } && !await users.IsLockedOutAsync(user) && await users.HasPasswordAsync(user))
        {
            if (await users.CheckPasswordAsync(user, password ?? ""))
            {
                await users.ResetAccessFailedCountAsync(user);
                await codes.SendAsync(user);
                await pending.SetAsync(HttpContext, user.Id);
                return RedirectToPage("Code");
            }
            await users.AccessFailedAsync(user);
        }
        ModelState.AddModelError("", "Sign-in failed. Check your email and password; after several attempts the account is locked for a while.");
        return Page();
    }
}
