using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Account;

public class CodeModel(UserManager<AppUser> users, SignInManager<AppUser> signIn, SignInCodes codes, PendingSignIn pending, AuditLog audit) : AppPage
{
    public IActionResult OnGet() => pending.Get(HttpContext) is null ? RedirectToPage("StaffSignIn") : Page();

    public async Task<IActionResult> OnPostAsync(string? code)
    {
        var userId = pending.Get(HttpContext);
        if (userId is null) return RedirectToPage("StaffSignIn");

        var user = await users.FindByIdAsync(userId);
        if (user is not { Disabled: false } || await users.IsLockedOutAsync(user) || !await codes.VerifyAsync(user.Id, code))
        {
            ModelState.AddModelError("", "That code is wrong or has expired.");
            return Page();
        }

        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
        await signIn.SignInAsync(user, isPersistent: false);
        pending.Clear(HttpContext);
        await audit.AddAsync(user.Email!, "Signed in");

        var roles = await users.GetRolesAsync(user);
        return RedirectToPage(
            roles.Contains(Roles.Admin) ? "/Admin/Users"
            : roles.Contains(Roles.Coordinator) ? "/Staff/Index"
            : roles.Contains(Roles.Doctor) ? "/Doctor/Index"
            : "/My/Index");
    }
}
