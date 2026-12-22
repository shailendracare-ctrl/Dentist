using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Review;

public class DoctorModel(DoctorService doctors, AppDb db, AuditLog audit) : AppPage
{
    public DoctorProfile Doctor { get; private set; } = null!;

    public List<Treatment> Choices { get; private set; } = [];

    private async Task<bool> LoadAsync(int id)
    {
        Choices = await db.Treatments.OrderBy(t => t.Specialty).ThenBy(t => t.Name).ToListAsync();
        return (Doctor = (await doctors.WithDetails().SingleOrDefaultAsync(d => d.Id == id))!) is not null;
    }

    public async Task<IActionResult> OnPostTreatmentsAsync(int id, List<int> treatments)
    {
        if (!await LoadAsync(id)) return NotFound();
        await doctors.ConfirmTreatmentsAsync(Doctor, treatments);
        await audit.AddAsync(User.ToActor().Name, $"Confirmed treatments for {Doctor.User.Email}");
        Notice = "Treatments confirmed.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnGetAsync(int id) => await LoadAsync(id) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id, DoctorStatus decision, string? note, bool licenceChecked)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!await TryAsync(() => doctors.DecideAsync(Doctor, decision, note ?? "", licenceChecked, User.ToActor()))) return Page();
        Notice = $"Saved: {decision}.";
        return RedirectToPage(new { id });
    }
}
