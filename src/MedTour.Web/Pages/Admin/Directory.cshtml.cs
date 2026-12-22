using System.ComponentModel.DataAnnotations;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Admin;

public class DirectoryModel(AppDb db, DocumentStore store, BusinessSettings settings, AuditLog audit) : AppPage
{
    public class Details
    {
        public string? Name { get; set; }
        public string? City { get; set; }
        public string? Address { get; set; }
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? OperatingCities { get; set; }
        public IFormFile? Photo { get; set; }
    }

    public List<DoctorProfile> Doctors { get; private set; } = [];
    public List<Clinic> Clinics { get; private set; } = [];
    public List<Partner> Partners { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Doctors = await db.Doctors.Include(d => d.User).OrderBy(d => d.User.FullName).ToListAsync();
        Clinics = await db.Clinics.Include(c => c.Doctors).OrderBy(c => c.City).ThenBy(c => c.Name).ToListAsync();
        Partners = await db.Partners.OrderBy(p => p.Name).ToListAsync();
    }

    public async Task<IActionResult> OnPostClinicAsync(int id, Details input)
    {
        var clinic = id == 0 ? new Clinic() : await db.Clinics.FindAsync(id);
        if (clinic is null) return NotFound();
        return await SaveAsync(clinic, input, async () =>
        {
            var (name, city) = (input.Name!.Trim(), input.City!.Trim());
            if (await db.Clinics.AnyAsync(c => c.Id != id && c.Name == name && c.City == city))
                throw new RuleException("That clinic is already listed in that city.");
            if (id == 0) db.Clinics.Add(clinic);
        });
    }

    public async Task<IActionResult> OnPostPartnerAsync(int id, PartnerKind kind, Details input)
    {
        var partner = id == 0 ? new Partner { Kind = kind } : await db.Partners.FindAsync(id);
        if (partner is null || !Enum.IsDefined(partner.Kind)) return NotFound();
        return await SaveAsync(partner, input, () =>
        {
            var cities = input.OperatingCities?.Trim() ?? "";
            if (cities.Length > 500) throw new RuleException("The list of operating cities is too long.");
            partner.OperatingCities = partner.Kind == PartnerKind.TravelAgency ? cities : "";
            if (id == 0) db.Partners.Add(partner);
            return Task.CompletedTask;
        });
    }

    private async Task<IActionResult> SaveAsync(IEstablishment e, Details input, Func<Task> more)
    {
        var old = e.PhotoStoredName;
        var ok = await TryAsync(async () =>
        {
            string Text(string? value, string what, int max, bool needed = false)
            {
                var text = value?.Trim() ?? "";
                if (needed && text.Length == 0) throw new RuleException($"{what} is needed.");
                if (text.Length > max) throw new RuleException($"{what} is too long.");
                return text;
            }
            var name = Text(input.Name, "Name", 150, needed: true);
            var city = Text(input.City, "City", 100, needed: true);
            var address = Text(input.Address, "Address", 300);
            var person = Text(input.ContactPerson, "Contact person", 100);
            var phone = Text(input.Phone, "Phone", 30);
            var email = Text(input.Email, "Email", 200);
            if (email.Length > 0 && !new EmailAddressAttribute().IsValid(email)) throw new RuleException("That email address is not valid.");
            await more();
            (e.Name, e.City, e.Address, e.ContactPerson, e.Phone, e.Email) = (name, city, address, person, phone, email);
            if (input.Photo is null) return;
            var max = await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024;
            await using var stream = input.Photo.OpenReadStream();
            (e.PhotoStoredName, e.PhotoContentType) = await store.SavePhotoAsync(stream, input.Photo.Length, max);
        });
        if (!ok) { db.ChangeTracker.Clear(); await OnGetAsync(); return Page(); }
        await db.SaveChangesAsync();
        if (old is not null && old != e.PhotoStoredName) store.Delete(old);
        await audit.AddAsync(User.ToActor().Name, $"Saved {e.Name} in the directory");
        Notice = $"{e.Name} saved.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemoveClinicAsync(int id) =>
        await db.Clinics.FindAsync(id) is { } clinic ? await RemoveAsync(clinic) : NotFound();

    public async Task<IActionResult> OnPostRemovePartnerAsync(int id) =>
        await db.Partners.FindAsync(id) is { } partner ? await RemoveAsync(partner) : NotFound();

    private async Task<IActionResult> RemoveAsync(IEstablishment e)
    {
        db.Remove(e);
        await db.SaveChangesAsync();
        if (e.PhotoStoredName is not null) store.Delete(e.PhotoStoredName);
        await audit.AddAsync(User.ToActor().Name, $"Removed {e.Name} from the directory");
        Notice = $"{e.Name} removed.";
        return RedirectToPage();
    }
}
