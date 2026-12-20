using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Admin;

public class DirectoryModel(AppDb db, DoctorService doctorService, DocumentStore store, BusinessSettings settings) : AppPage
{
    public List<DoctorProfile> Doctors { get; private set; } = [];
    public List<Clinic> Clinics { get; private set; } = [];
    public List<Partner> Partners { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Doctors = await db.Doctors.Include(d => d.User).OrderBy(d => d.User.FullName).ToListAsync();
        Clinics = await db.Clinics.OrderBy(c => c.City).ThenBy(c => c.Name).ToListAsync();
        Partners = await db.Partners.OrderBy(p => p.Kind).ThenBy(p => p.Name).ToListAsync();
    }

    private static bool Filled(params string?[] values) => values.All(v => !string.IsNullOrWhiteSpace(v) && v.Length <= 200);

    public async Task<IActionResult> OnPostClinicAsync(string? name, string? city)
    {
        if (Filled(name, city))
        {
            await doctorService.ClinicAsync(name!, city!);
            await db.SaveChangesAsync();
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostClinicDetailsAsync(int id, string? address, IFormFile? photo)
    {
        if (await db.Clinics.FindAsync(id) is not { } clinic) return NotFound();
        var old = clinic.PhotoStoredName;
        var ok = await TryAsync(async () =>
        {
            if (address is { Length: > 300 }) throw new RuleException("The address is too long.");
            clinic.Address = address?.Trim() ?? "";
            if (photo is null) return;
            var max = await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024;
            await using var stream = photo.OpenReadStream();
            (clinic.PhotoStoredName, clinic.PhotoContentType) = await store.SavePhotoAsync(stream, photo.Length, max);
        });
        if (!ok) { await OnGetAsync(); return Page(); }
        await db.SaveChangesAsync();
        if (old is not null && old != clinic.PhotoStoredName) store.Delete(old);
        Notice = "Clinic saved.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostPartnerAsync(PartnerKind kind, string? name, string? city, string? contact)
    {
        if (Filled(name, city, contact) && Enum.IsDefined(kind))
        {
            db.Partners.Add(new Partner { Kind = kind, Name = name!.Trim(), City = city!.Trim(), Contact = contact!.Trim() });
            await db.SaveChangesAsync();
        }
        return RedirectToPage();
    }
}
