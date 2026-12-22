using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Staff;

public class CaseModel(CaseService cases, ShortlistService shortlists, CallService calls, FormService forms, AppDb db) : AppPage
{
    public List<SelectListItem> Doctors { get; private set; } = [];
    public List<DateTimeOffset> Slots { get; private set; } = [];
    public string Site => BaseUrl;
    public List<(int Id, string Name)> FormChoices { get; private set; } = [];
    public PatientCase Case { get; private set; } = null!;
    private string Me => User.ToActor().Name;

    public async Task<IActionResult> OnGetAsync(string code)
    {
        if (!await LoadAsync(code)) return NotFound();
        await cases.MarkReadAsync(Case, byPatient: false);
        foreach (var e in Case.Shortlist) await shortlists.MarkReadAsync(e, byDoctor: false);
        return Page();
    }

    public Task<IActionResult> OnPostMessageAsync(string code, string? body, bool note) =>
        ActAsync(code, () => cases.AddMessageAsync(Case, body, fromPatient: false, note, Me, BaseUrl), note ? "Note saved." : "Message sent.");

    public Task<IActionResult> OnPostUploadAsync(string code, IFormFile? file, bool consent) =>
        ActAsync(code, () => cases.UploadReportAsync(Case, file, consent, Me), "File uploaded.");

    public Task<IActionResult> OnPostRequestReportsAsync(string code) =>
        ActAsync(code, () => cases.RequestReportsAsync(Case, Me, BaseUrl), "Reports requested.");

    public Task<IActionResult> OnPostSendFormAsync(string code, int treatmentId) =>
        ActAsync(code, () => forms.SendAsync(Case, treatmentId, Me, BaseUrl), "Form sent to the patient.");

    public Task<IActionResult> OnPostWithdrawFormAsync(string code, int formId) =>
        ActAsync(code, () => forms.WithdrawAsync(Case, formId, Me), "Form withdrawn.");

    public Task<IActionResult> OnPostCloseAsync(string code, string? reason) =>
        ActAsync(code, () => cases.CloseAsync(Case, reason, Me), "Application closed.");

    public Task<IActionResult> OnPostReopenAsync(string code) =>
        ActAsync(code, () => cases.ReopenAsync(Case, Me), "Application reopened.");

    public Task<IActionResult> OnPostConsentAsync(string code, bool consent) =>
        ActAsync(code, () => consent ? shortlists.RecordShareConsentAsync(Case, Me) : Task.CompletedTask, "Consent recorded.");

    public Task<IActionResult> OnPostAddDoctorAsync(string code, int doctorId, string? reason, string? interest, string? summary) =>
        ActAsync(code, () => shortlists.AddAsync(Case, doctorId, reason, interest, summary, Me, BaseUrl), "Doctor added.");

    public Task<IActionResult> OnPostWithdrawAsync(string code, int entryId) =>
        ActAsync(code, () => shortlists.WithdrawAsync(Case, entryId, Me), "Doctor removed.");

    public Task<IActionResult> OnPostDoctorMessageAsync(string code, int entryId, string? body) =>
        ActAsync(code, () => Case.Shortlist.FirstOrDefault(e => e.Id == entryId && !e.Withdrawn) is { } e
            ? shortlists.MessageAsync(Case, e, body, fromDoctor: false, Me, BaseUrl)
            : throw new RuleException("That doctor is not on the shortlist."), "Message sent to the doctor.");

    public Task<IActionResult> OnPostReleaseAsync(string code, string? recommendation) =>
        ActAsync(code, () => shortlists.ReleaseAsync(Case, recommendation, Me, BaseUrl), "Options shown to the patient.");

    public Task<IActionResult> OnPostFeeAsync(string code, string? reference) =>
        ActAsync(code, () => shortlists.ConfirmFeeAsync(Case, reference, Me), "Fee confirmed.");

    public Task<IActionResult> OnPostBackAsync(string code, string? reason) =>
        ActAsync(code, () => shortlists.GoBackAsync(Case, reason, Me), "Moved back a step.");

    public Task<IActionResult> OnPostBookAsync(string code, string? slot, DateTime? local, string? zone, CallPurpose purpose) =>
        ActAsync(code, () =>
        {
            DateTimeOffset start;
            if (local is { } typed) start = CallService.FromLocal(typed, zone);
            else if (!DateTimeOffset.TryParse(slot, System.Globalization.CultureInfo.InvariantCulture, out start))
                throw new RuleException("Pick a time or type one.");
            return calls.BookAsync(Case, start, purpose, Me, BaseUrl);
        }, "Call booked. The patient and doctor have been emailed.");

    public Task<IActionResult> OnPostFinishCallAsync(string code, int callId, CallStatus status, string? notes) =>
        ActAsync(code, () => calls.FinishAsync(Case, callId, status, notes, Me, BaseUrl), "Call updated.");

    private async Task<IActionResult> ActAsync(string code, Func<Task> action, string done)
    {
        if (!await LoadAsync(code)) return NotFound();
        if (!await TryAsync(action)) return Page();
        Notice = done;
        return RedirectToPage(new { code });
    }

    private static string Performs(DoctorProfile d)
    {
        var names = d.Treatments.Where(t => t.Confirmed).Select(t => t.Treatment.Name).Order().ToList();
        return names.Count == 0 ? "" : ": " + string.Join(", ", names);
    }

    private async Task<bool> LoadAsync(string code)
    {
        var found = await cases.WithDetails().SingleOrDefaultAsync(c => c.Code == code);
        if (found is null) return false;
        Case = found;
        FormChoices = await forms.AvailableAsync();
        if (CallService.CanBook(Case)) Slots = await calls.FreeSlotsAsync(ShortlistService.Chosen(Case)!.Doctor);
        Doctors = [.. (await db.Doctors.Include(d => d.User).Include(d => d.Clinics)
                .Include(d => d.Treatments).ThenInclude(t => t.Treatment)
                .Where(d => d.Status == DoctorStatus.Approved && !d.User.Disabled).ToListAsync())
            .OrderBy(d => d.User.FullName)
            .Select(d => new SelectListItem($"{d.User.FullName}, {d.Specialty} ({string.Join("; ", d.Clinics.Select(c => c.City))}){Performs(d)}", d.Id.ToString()))];
        return true;
    }
}
