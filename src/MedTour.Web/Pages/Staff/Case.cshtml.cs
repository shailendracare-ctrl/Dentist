using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Staff;

public class CaseModel(CaseService cases) : AppPage
{
    public PatientCase Case { get; private set; } = null!;
    private string Me => User.ToActor().Name;

    public async Task<IActionResult> OnGetAsync(string code)
    {
        if (!await LoadAsync(code)) return NotFound();
        await cases.MarkReadAsync(Case, byPatient: false);
        return Page();
    }

    public Task<IActionResult> OnPostMessageAsync(string code, string? body, bool note) =>
        ActAsync(code, () => cases.AddMessageAsync(Case, body, fromPatient: false, note, Me, BaseUrl), note ? "Note saved." : "Message sent.");

    public Task<IActionResult> OnPostUploadAsync(string code, IFormFile? file, bool consent) =>
        ActAsync(code, () => cases.UploadReportAsync(Case, file, consent, Me), "File uploaded.");

    public Task<IActionResult> OnPostRequestReportsAsync(string code) =>
        ActAsync(code, () => cases.RequestReportsAsync(Case, Me, BaseUrl), "Reports requested.");

    public Task<IActionResult> OnPostCloseAsync(string code, string? reason) =>
        ActAsync(code, () => cases.CloseAsync(Case, reason, Me), "Application closed.");

    public Task<IActionResult> OnPostReopenAsync(string code) =>
        ActAsync(code, () => cases.ReopenAsync(Case, Me), "Application reopened.");

    private async Task<IActionResult> ActAsync(string code, Func<Task> action, string done)
    {
        if (!await LoadAsync(code)) return NotFound();
        if (!await TryAsync(action)) return Page();
        Notice = done;
        return RedirectToPage(new { code });
    }

    private async Task<bool> LoadAsync(string code)
    {
        var found = await cases.WithDetails().SingleOrDefaultAsync(c => c.Code == code);
        if (found is null) return false;
        Case = found;
        return true;
    }
}
