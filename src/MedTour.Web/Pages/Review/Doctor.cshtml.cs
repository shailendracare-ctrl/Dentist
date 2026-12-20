using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Review;

public class DoctorModel(DoctorService doctors) : AppPage
{
    public DoctorProfile Doctor { get; private set; } = null!;

    private async Task<bool> LoadAsync(int id) =>
        (Doctor = (await doctors.WithDetails().SingleOrDefaultAsync(d => d.Id == id))!) is not null;

    public async Task<IActionResult> OnGetAsync(int id) => await LoadAsync(id) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id, DoctorStatus decision, string? note, bool licenceChecked)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!await TryAsync(() => doctors.DecideAsync(Doctor, decision, note ?? "", licenceChecked, User.ToActor()))) return Page();
        Notice = $"Saved: {decision}.";
        return RedirectToPage(new { id });
    }
}
