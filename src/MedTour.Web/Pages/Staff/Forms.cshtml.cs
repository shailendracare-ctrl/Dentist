using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Staff;

public class FormsModel(AppDb db, BusinessSettings settings, AuditLog audit, DocumentStore store) : AppPage
{
    public List<(int Id, string Name, bool Published, int Count)> Treatments { get; private set; } = [];
    public Treatment? Selected { get; private set; }
    public List<FormQuestion> Questions { get; private set; } = [];

    public static string Label(QuestionKind k) => k switch
    {
        QuestionKind.LongText => "Long text",
        QuestionKind.Choice => "Choose from a list",
        QuestionKind.YesNo => "Yes or no",
        QuestionKind.Information => "Information to read (no answer)",
        QuestionKind.File => "File from the patient",
        _ => "Short text",
    };

    private async Task LoadAsync(int? treatment)
    {
        var all = await db.Treatments.OrderBy(t => t.Name).ToListAsync();
        var used = await db.FormQuestions.Select(q => q.TreatmentId).ToListAsync();
        Treatments = [.. all.Select(t => (t.Id, t.Name, t.Published, used.Count(id => id == t.Id)))];
        Selected = all.FirstOrDefault(t => t.Id == treatment);
        if (Selected is not null) Questions = await InOrderAsync(Selected.Id);
    }

    private Task<List<FormQuestion>> InOrderAsync(int treatment) =>
        db.FormQuestions.Where(q => q.TreatmentId == treatment).OrderBy(q => q.Position).ThenBy(q => q.Id).ToListAsync();

    private async Task DeleteUnusedAsync(string storedName)
    {
        if (storedName != "" && !await db.CaseFormItems.AnyAsync(i => i.StoredName == storedName)) store.Delete(storedName);
    }

    public Task OnGetAsync(int? treatment) => LoadAsync(treatment);

    public async Task<IActionResult> OnPostSaveAsync(int treatment, int id, string? text, QuestionKind kind, string? options, bool required, IFormFile? file, bool removeFile)
    {
        if (await db.Treatments.FindAsync(treatment) is not { } t) return NotFound();
        var questions = await InOrderAsync(treatment);
        var question = questions.FirstOrDefault(q => q.Id == id);
        if (id != 0 && question is null) return NotFound();
        var ok = await TryAsync(async () =>
        {
            var wording = text?.Trim() ?? "";
            if (wording.Length is 0 or > 1000) throw new RuleException("Write the question or information, in 1,000 characters at most.");
            if (!Enum.IsDefined(kind)) throw new RuleException("Choose an answer type.");
            var draft = new FormQuestion { Kind = kind, Options = options ?? "" };
            var choices = kind == QuestionKind.Choice ? draft.Choices.Distinct().ToArray() : [];
            if (kind == QuestionKind.Choice && (choices.Length < 2 || choices.Length > 20 || choices.Any(c => c.Length > 100)))
                throw new RuleException("Give 2 to 20 choices, one per line, each 100 characters at most.");
            var max = await settings.GetAsync(BusinessSettings.MaxFormQuestions);
            if (question is null && questions.Count >= max) throw new RuleException($"A form can have {max} extra items.");
            var info = kind == QuestionKind.Information;
            if (file is not null && !info) throw new RuleException("Only an information block can carry your file.");
            (string StoredName, string ContentType)? saved = null;
            if (file is not null)
            {
                await using var content = file.OpenReadStream();
                saved = await store.SaveAsync(content, file.Length, await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024);
            }
            if (question is null)
            {
                question = new FormQuestion { TreatmentId = treatment, Position = questions.Count == 0 ? 1 : questions[^1].Position + 1 };
                db.FormQuestions.Add(question);
            }
            (question.Text, question.Kind, question.Options, question.Required) = (wording, kind, string.Join('\n', choices), required);
            var old = question.StoredName;
            if (saved is { } s) (question.FileName, question.StoredName, question.ContentType) = (Path.GetFileName(file!.FileName), s.StoredName, s.ContentType);
            else if (removeFile || !info) question.FileName = question.StoredName = question.ContentType = "";
            if (info) question.Required = false;
            await db.SaveChangesAsync();
            if (old != question.StoredName) await DeleteUnusedAsync(old);
            await audit.AddAsync(User.ToActor().Name, $"Saved a question on the {t.Name} form");
        });
        if (!ok) { await LoadAsync(treatment); return Page(); }
        Notice = "Question saved.";
        return RedirectToPage(new { treatment });
    }

    public async Task<IActionResult> OnPostUpAsync(int treatment, int id)
    {
        var questions = await InOrderAsync(treatment);
        var at = questions.FindIndex(q => q.Id == id);
        if (at < 0) return NotFound();
        if (at > 0) (questions[at - 1], questions[at]) = (questions[at], questions[at - 1]);
        for (var i = 0; i < questions.Count; i++) questions[i].Position = i + 1;
        await db.SaveChangesAsync();
        return RedirectToPage(new { treatment });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int treatment, int id)
    {
        if (await db.FormQuestions.Include(q => q.Treatment).SingleOrDefaultAsync(q => q.Id == id && q.TreatmentId == treatment) is not { } q)
            return NotFound();
        db.FormQuestions.Remove(q);
        await db.SaveChangesAsync();
        await DeleteUnusedAsync(q.StoredName);
        await audit.AddAsync(User.ToActor().Name, $"Deleted a question from the {q.Treatment.Name} form");
        Notice = "Question deleted.";
        return RedirectToPage(new { treatment });
    }
}
