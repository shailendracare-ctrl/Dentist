using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MedTour.Web.Pages;

public abstract class AppPage : PageModel
{
    /// <summary>A message shown once, after a redirect.</summary>
    [TempData] public string? Notice { get; set; }

    protected string BaseUrl => HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Site:BaseUrl"]
        ?? $"{Request.Scheme}://{Request.Host}";

    /// <summary>Runs an action; a broken business rule becomes a message on the page.</summary>
    protected async Task<bool> TryAsync(Func<Task> action)
    {
        try { await action(); return true; }
        catch (RuleException e) { ModelState.AddModelError("", e.Message); return false; }
    }
}
