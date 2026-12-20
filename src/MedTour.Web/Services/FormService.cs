using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Services;

/// <summary>Sending a treatment's form to a patient, and receiving it back.</summary>
public class FormService(AppDb db, CaseService cases, BusinessSettings settings, DocumentStore store, AuditLog audit, TimeProvider time)
{
    /// <summary>The treatments that have a form, for the coordinator or doctor to pick from.</summary>
    public async Task<List<(int Id, string Name)>> AvailableAsync() =>
        [.. (await db.Treatments.Where(t => db.FormQuestions.Any(q => q.TreatmentId == t.Id)).OrderBy(t => t.Name).ToListAsync())
            .Select(t => (t.Id, t.Name))];

    public async Task SendAsync(PatientCase c, int treatmentId, string byName, string baseUrl)
    {
        if (c.State == CaseState.Closed) throw new RuleException("This application is closed.");
        var treatment = await db.Treatments.FindAsync(treatmentId) ?? throw new RuleException("Choose a form.");
        var questions = await db.FormQuestions.Where(q => q.TreatmentId == treatmentId).OrderBy(q => q.Position).ThenBy(q => q.Id).ToListAsync();
        if (questions.Count == 0) throw new RuleException("That form is empty.");
        if (c.Forms.Any(f => f.Name == treatment.Name && f.SubmittedAt is null))
            throw new RuleException("The patient already has that form to fill in.");
        c.Forms.Add(new CaseForm
        {
            Name = treatment.Name, SentByName = byName, SentAt = time.GetUtcNow(),
            Items = [.. questions.Select(q => new CaseFormItem
            {
                Text = q.Text, Kind = q.Kind, Options = q.Options, Required = q.Required,
                FileName = q.FileName, StoredName = q.StoredName, ContentType = q.ContentType,
            })],
        });
        await cases.AddMessageAsync(c, $"Please fill in the {treatment.Name} form on this page.", fromPatient: false, note: false, byName, baseUrl);
        await audit.AddAsync(byName, $"{c.Code}: {treatment.Name} form sent");
    }

    /// <summary>For a form sent by mistake. Once answered it stays on record.</summary>
    public async Task WithdrawAsync(PatientCase c, int formId, string byName)
    {
        var form = c.Forms.FirstOrDefault(f => f.Id == formId && f.SubmittedAt is null)
            ?? throw new RuleException("Only a form that is not yet answered can be withdrawn.");
        c.Forms.Remove(form);
        db.CaseForms.Remove(form);
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: {form.Name} form withdrawn");
    }

    public async Task SubmitAsync(PatientCase c, int formId, IReadOnlyDictionary<int, string?> answers, IFormFileCollection uploads,
        bool consent, string baseUrl)
    {
        if (c.State == CaseState.Closed) throw new RuleException("This application is closed.");
        var form = c.Forms.FirstOrDefault(f => f.Id == formId && f.SubmittedAt is null)
            ?? throw new RuleException("That form is not waiting for an answer.");

        // Check everything before keeping anything.
        var given = new Dictionary<CaseFormItem, string>();
        var files = new List<(CaseFormItem Item, IFormFile File)>();
        foreach (var item in form.Items.OrderBy(i => i.Id))
        {
            if (item.Kind == QuestionKind.Information) continue;
            if (item.Kind == QuestionKind.File)
            {
                if (uploads.GetFile($"Files[{item.Id}]") is { } file) files.Add((item, file));
                else if (item.Required) throw new RuleException($"Please attach a file: {item.Text}");
                continue;
            }
            var answer = answers.GetValueOrDefault(item.Id)?.Trim() ?? "";
            if (item.Choices.Length > 0 && !item.Choices.Contains(answer)) answer = "";
            if (answer.Length > (item.Kind == QuestionKind.LongText ? 2000 : 200)) throw new RuleException($"Shorten your answer to: {item.Text}");
            if (answer == "" && item.Required) throw new RuleException($"Please answer: {item.Text}");
            given[item] = answer;
        }
        if (files.Count > 0 && c.ReportConsentAt is null && !consent) throw new RuleException("We need your consent to receive your files.");
        if (c.Reports.Count + files.Count > await settings.GetAsync(BusinessSettings.MaxReportsPerCase))
            throw new RuleException("This application has too many files. Send a message instead.");

        var maxBytes = await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024;
        var now = time.GetUtcNow();
        var saved = new List<string>();
        try
        {
            foreach (var (item, file) in files)
            {
                await using var content = file.OpenReadStream();
                var (stored, contentType) = await store.SaveAsync(content, file.Length, maxBytes);
                saved.Add(stored);
                var fileName = Path.GetFileName(file.FileName);
                c.Reports.Add(new CaseReport { FileName = fileName, StoredName = stored, ContentType = contentType, ByName = c.Patient.FullName, UploadedAt = now });
                given[item] = "File: " + fileName;
            }
        }
        catch
        {
            saved.ForEach(store.Delete);
            throw;
        }
        foreach (var (item, answer) in given) item.Answer = answer;
        if (files.Count > 0) c.ReportConsentAt ??= now;
        form.SubmittedAt = now;
        await cases.AddMessageAsync(c, $"I have filled in the {form.Name} form.", fromPatient: true, note: false, c.Patient.FullName, baseUrl);
        await audit.AddAsync(c.Patient.FullName, $"{c.Code}: {form.Name} form filled in");
    }
}
