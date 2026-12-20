using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Account;

public class ExternalLoginModel(SignInManager<AppUser> signIn, UserManager<AppUser> users, GoogleSignIn google,
    IAuthenticationSchemeProvider schemes, AuditLog audit) : AppPage
{
    public async Task<IActionResult> OnPostAsync()
    {
        if (await schemes.GetSchemeAsync(GoogleSignIn.Scheme) is null) return NotFound();
        var back = Url.Page("ExternalLogin", "Return");
        return Challenge(signIn.ConfigureExternalAuthenticationProperties(GoogleSignIn.Scheme, back), GoogleSignIn.Scheme);
    }

    public IActionResult OnGet(bool failed = false)
    {
        if (!failed) return RedirectToPage("StaffSignIn");
        ModelState.AddModelError("", "Google did not confirm the sign-in. Please try again.");
        return Page();
    }

    public async Task<IActionResult> OnGetReturnAsync()
    {
        var info = await signIn.GetExternalLoginInfoAsync();
        var user = info is null ? null : await google.ResolveAsync(info.Principal);
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        if (user is null)
        {
            ModelState.AddModelError("", "This Google account is not linked to a staff account. Ask an admin to add your email, or sign in with your password.");
            return Page();
        }
        await signIn.SignInAsync(user, isPersistent: false);
        await audit.AddAsync(user.Email!, "Signed in with Google");
        var roles = await users.GetRolesAsync(user);
        return RedirectToPage(roles.Contains(Roles.Admin) ? "/Admin/Users"
            : roles.Contains(Roles.Coordinator) ? "/Staff/Index" : "/Doctor/Index");
    }
}
