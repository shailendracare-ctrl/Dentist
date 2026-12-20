using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Doctor;

public class IndexModel(DoctorService doctors) : AppPage
{
    public DoctorProfile Doctor { get; private set; } = null!;

    private async Task LoadAsync() => Doctor = await doctors.ForUserAsync(User.ToActor().Id);

    public Task OnGetAsync() => LoadAsync();

    public async Task<IActionResult> OnPostUploadAsync(DocumentKind kind, IFormFile? file)
    {
        await LoadAsync();
        var ok = await TryAsync(async () =>
        {
            if (file is null) throw new RuleException("Choose a file.");
            await using var stream = file.OpenReadStream();
            await doctors.UploadAsync(Doctor, kind, file.FileName, stream, file.Length, User.ToActor());
        });
        if (!ok) return Page();
        Notice = "Uploaded.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSubmitAsync()
    {
        await LoadAsync();
        if (!await TryAsync(() => doctors.SubmitAsync(Doctor, User.ToActor()))) return Page();
        Notice = "Submitted. We will email you when it has been reviewed.";
        return RedirectToPage();
    }
}
