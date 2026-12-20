using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.My;

public class CaseModel(CaseService cases, ShortlistService shortlists, CallService calls, BusinessSettings settings, FormService forms) : AppPage
{
    public PatientCase Case { get; private set; } = null!;
    public long ReplyHours { get; private set; }
    public List<DateTimeOffset> Slots { get; private set; } = [];
    public long SlotChoices { get; private set; }
    /// <summary>What was typed, kept when a form is sent back for correction.</summary>
    public Dictionary<int, string?> Answers { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(string code)
    {
        if (!await LoadAsync(code)) return NotFound();
        await cases.MarkReadAsync(Case, byPatient: true);
        return Page();
    }

    public Task<IActionResult> OnPostMessageAsync(string code, string? body) =>
        ActAsync(code, () => cases.AddMessageAsync(Case, body, fromPatient: true, note: false, Case.Patient.FullName, BaseUrl), "Message sent.");

    public Task<IActionResult> OnPostUploadAsync(string code, IFormFile? file, bool consent) =>
        ActAsync(code, () => cases.UploadReportAsync(Case, file, consent, Case.Patient.FullName), "File uploaded.");

    public Task<IActionResult> OnPostFormAsync(string code, int formId, bool consent) =>
        ActAsync(code, () =>
        {
            foreach (var key in Request.Form.Keys.Where(k => k.StartsWith("Answers[") && k.EndsWith(']')))
                if (int.TryParse(key["Answers[".Length..^1], out var id)) Answers[id] = Request.Form[key];
            return forms.SubmitAsync(Case, formId, Answers, Request.Form.Files, consent, BaseUrl);
        }, "Thank you. Your answers are sent.");

    public Task<IActionResult> OnPostConsentAsync(string code, bool consent) =>
        ActAsync(code, () => consent ? shortlists.RecordShareConsentAsync(Case, Case.Patient.FullName) : Task.CompletedTask, "Thank you.");

    public Task<IActionResult> OnPostChooseAsync(string code, int entryId) =>
        ActAsync(code, () => shortlists.ChooseAsync(Case, entryId, Case.Patient.FullName), "Your choice is saved.");

    public Task<IActionResult> OnPostTimesAsync(string code, string? zone, List<string> times) =>
        ActAsync(code, () => calls.RequestAsync(Case, zone, times), "Your preferred times are sent to your coordinator.");

    private async Task<IActionResult> ActAsync(string code, Func<Task> action, string done)
    {
        if (!await LoadAsync(code)) return NotFound();
        if (!await TryAsync(action)) return Page();
        Notice = done;
        return RedirectToPage(new { code });
    }

    /// <summary>Only the patient's own application: anyone else's ID looks like it does not exist.</summary>
    private async Task<bool> LoadAsync(string code)
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var found = await cases.WithDetails().SingleOrDefaultAsync(c => c.Code == code && c.PatientUserId == me);
        if (found is null) return false;
        Case = found;
        ReplyHours = await settings.GetAsync(BusinessSettings.ReplyHours);
        SlotChoices = await settings.GetAsync(BusinessSettings.CallSlotChoices);
        if (CallService.CanBook(Case)) Slots = await calls.FreeSlotsAsync(ShortlistService.Chosen(Case)!.Doctor);
        return true;
    }
}
