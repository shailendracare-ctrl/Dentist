using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Doctor;

public class CaseModel(CaseService cases, ShortlistService shortlists, AuditLog audit, FormService forms) : AppPage
{
    public PatientCase Case { get; private set; } = null!;
    public ShortlistEntry Entry { get; private set; } = null!;
    public List<(int Id, string Name)> FormChoices { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(string code)
    {
        if (!await LoadAsync(code)) return NotFound();
        await shortlists.MarkReadAsync(Entry, byDoctor: true);
        await audit.AddAsync(Entry.Doctor.User.Email!, $"{code}: case opened");
        return Page();
    }

    public Task<IActionResult> OnPostOpinionAsync(string code, bool decline, string? opinion, string? quote, string? fee) =>
        ActAsync(code, () => shortlists.RespondAsync(Case, Entry, decline, opinion, quote, fee), "Your answer is saved.");

    public Task<IActionResult> OnPostSendFormAsync(string code, int treatmentId) =>
        ActAsync(code, () => forms.SendAsync(Case, treatmentId, Entry.Doctor.User.FullName, BaseUrl), "Form sent to the patient.");

    public Task<IActionResult> OnPostMessageAsync(string code, string? body) =>
        ActAsync(code, () => shortlists.MessageAsync(Case, Entry, body, fromDoctor: true, Entry.Doctor.User.FullName, BaseUrl), "Message sent.");

    private async Task<IActionResult> ActAsync(string code, Func<Task> action, string done)
    {
        if (!await LoadAsync(code)) return NotFound();
        if (!await TryAsync(action)) return Page();
        Notice = done;
        return RedirectToPage(new { code });
    }

    /// <summary>A doctor who is not (or no longer) on the case sees the same "not found" as a wrong ID.</summary>
    private async Task<bool> LoadAsync(string code)
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var found = await cases.WithDetails().SingleOrDefaultAsync(c => c.Code == code);
        var entry = found?.Shortlist.FirstOrDefault(e => e.Doctor.UserId == me);
        if (found is null || entry is null || !ShortlistService.MayView(found, entry)) return false;
        (Case, Entry) = (found, entry);
        FormChoices = await forms.AvailableAsync();
        return true;
    }
}
