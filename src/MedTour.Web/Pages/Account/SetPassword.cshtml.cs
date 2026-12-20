using MedTour.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Account;

public class SetPasswordModel(UserManager<AppUser> users) : AppPage
{
    [BindProperty(SupportsGet = true)] public string UserId { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string Token { get; set; } = "";

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? password)
    {
        var user = await users.FindByIdAsync(UserId);
        var result = user is null ? null : await users.ResetPasswordAsync(user, Token, password ?? "");
        if (result is { Succeeded: true })
        {
            Notice = "Password saved. You can sign in now.";
            return RedirectToPage("StaffSignIn");
        }
        foreach (var message in result?.Errors.Select(e => e.Description) ?? ["This link is not valid."])
            ModelState.AddModelError("", message);
        return Page();
    }
}
