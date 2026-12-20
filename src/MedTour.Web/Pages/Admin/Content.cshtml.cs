using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Admin;

// Room for the largest video the setting allows, plus the form around it.
[RequestSizeLimit(105L * 1024 * 1024)]
public class ContentModel(AppDb db, SiteContent site, DocumentStore store, BusinessSettings settings, AuditLog audit) : AppPage
{
    public Contacts Contacts { get; private set; } = null!;
    public List<Testimonial> Testimonials { get; private set; } = [];
    public List<Treatment> Treatments { get; private set; } = [];
    public bool HasVideo { get; private set; }
    public long MaxVideoMb { get; private set; }

    private async Task LoadAsync()
    {
        Contacts = await site.ContactsAsync();
        HasVideo = await site.VideoAsync() is not null;
        MaxVideoMb = await settings.GetAsync(BusinessSettings.MaxVideoMb);
        Treatments = await db.Treatments.OrderBy(t => t.Id).ToListAsync();
        Testimonials = await db.Testimonials.OrderByDescending(t => t.Id).ToListAsync();
    }

    public Task OnGetAsync() => LoadAsync();

    private async Task<IActionResult> DoneAsync(string what)
    {
        await audit.AddAsync(User.ToActor().Name, what);
        Notice = what + ".";
        return RedirectToPage();
    }

    private async Task<IActionResult> FailedAsync()
    {
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostContactsAsync(string? phone, string? whatsapp, string? email, string? address)
    {
        static string Clean(string? v) => (v ?? "").Trim() is var t && t.Length > 300 ? t[..300] : t;
        await site.SaveContactsAsync(new(Clean(phone), Clean(whatsapp), Clean(email), Clean(address)));
        return await DoneAsync("Contact details saved");
    }

    public async Task<IActionResult> OnPostVideoAsync(IFormFile? file)
    {
        var old = await site.VideoAsync();
        var ok = await TryAsync(async () =>
        {
            if (file is null) throw new RuleException("Choose a video.");
            var max = await settings.GetAsync(BusinessSettings.MaxVideoMb) * 1024 * 1024;
            await using var stream = file.OpenReadStream();
            var (name, type) = await store.SaveVideoAsync(stream, file.Length, max);
            await site.SetVideoAsync(name, type);
        });
        if (!ok) return await FailedAsync();
        if (old is { } previous) store.Delete(previous.StoredName);
        return await DoneAsync("Video uploaded");
    }

    public async Task<IActionResult> OnPostRemoveVideoAsync()
    {
        if (await site.VideoAsync() is { } video)
        {
            await site.SetVideoAsync("", "");
            store.Delete(video.StoredName);
        }
        return await DoneAsync("Video removed");
    }

    public async Task<IActionResult> OnPostTreatmentAsync(string? name, string? specialty, string? description, IFormFile? photo)
    {
        var ok = await TryAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(specialty) || string.IsNullOrWhiteSpace(description))
                throw new RuleException("Treatment, specialty and description are needed.");
            if (name.Length > 100 || specialty.Length > 100 || description.Length > 200) throw new RuleException("That is too long.");
            var treatment = new Treatment { Name = name.Trim(), Specialty = specialty.Trim(), Description = description.Trim() };
            if (photo is not null) await SavePhotoAsync(treatment, photo);
            db.Treatments.Add(treatment);
            await db.SaveChangesAsync();
        });
        return ok ? await DoneAsync("Treatment added") : await FailedAsync();
    }

    private async Task SavePhotoAsync(Treatment treatment, IFormFile photo)
    {
        var max = await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024;
        await using var stream = photo.OpenReadStream();
        (treatment.PhotoStoredName, treatment.PhotoContentType) = await store.SavePhotoAsync(stream, photo.Length, max);
    }

    public async Task<IActionResult> OnPostTreatmentPhotoAsync(int id, IFormFile? photo)
    {
        if (await db.Treatments.FindAsync(id) is not { } t) return NotFound();
        var old = t.PhotoStoredName;
        var ok = await TryAsync(async () =>
        {
            if (photo is null) throw new RuleException("Choose a picture.");
            await SavePhotoAsync(t, photo);
            await db.SaveChangesAsync();
        });
        if (!ok) return await FailedAsync();
        if (old is not null) store.Delete(old);
        return await DoneAsync("Treatment picture saved");
    }

    public async Task<IActionResult> OnPostDeleteTreatmentAsync(int id)
    {
        if (await db.Treatments.FindAsync(id) is not { } t) return NotFound();
        db.Treatments.Remove(t);
        await db.SaveChangesAsync();
        if (t.PhotoStoredName is not null) store.Delete(t.PhotoStoredName);
        return await DoneAsync($"Treatment deleted: {t.Name}");
    }

    public async Task<IActionResult> OnPostToggleTreatmentAsync(int id)
    {
        if (await db.Treatments.FindAsync(id) is not { } t) return NotFound();
        t.Published = !t.Published;
        await db.SaveChangesAsync();
        return await DoneAsync(t.Published ? "Treatment shown" : "Treatment hidden");
    }

    public async Task<IActionResult> OnPostTestimonialAsync(string? name, string? country, string? text, bool consent, IFormFile? photo)
    {
        var ok = await TryAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(country) || string.IsNullOrWhiteSpace(text))
                throw new RuleException("Name, country and words are needed.");
            if (name.Length > 100 || country.Length > 100 || text.Length > 400) throw new RuleException("That is too long.");
            if (!consent) throw new RuleException("Publish a testimonial only with the patient's agreement.");
            var testimonial = new Testimonial { Name = name.Trim(), Country = country.Trim(), Text = text.Trim() };
            if (photo is not null) await SavePhotoAsync(testimonial, photo);
            db.Testimonials.Add(testimonial);
            await db.SaveChangesAsync();
        });
        return ok ? await DoneAsync("Testimonial added") : await FailedAsync();
    }

    private async Task SavePhotoAsync(Testimonial testimonial, IFormFile photo)
    {
        var max = await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024;
        await using var stream = photo.OpenReadStream();
        (testimonial.PhotoStoredName, testimonial.PhotoContentType) = await store.SavePhotoAsync(stream, photo.Length, max);
    }

    public async Task<IActionResult> OnPostTestimonialPhotoAsync(int id, IFormFile? photo)
    {
        if (await db.Testimonials.FindAsync(id) is not { } t) return NotFound();
        var old = t.PhotoStoredName;
        var ok = await TryAsync(async () =>
        {
            if (photo is null) throw new RuleException("Choose a photo.");
            await SavePhotoAsync(t, photo);
            await db.SaveChangesAsync();
        });
        if (!ok) return await FailedAsync();
        if (old is not null) store.Delete(old);
        return await DoneAsync("Patient photo saved");
    }

    public async Task<IActionResult> OnPostDeleteTestimonialAsync(int id)
    {
        if (await db.Testimonials.FindAsync(id) is not { } t) return NotFound();
        db.Testimonials.Remove(t);
        await db.SaveChangesAsync();
        if (t.PhotoStoredName is not null) store.Delete(t.PhotoStoredName);
        return await DoneAsync("Testimonial deleted");
    }

    public async Task<IActionResult> OnPostToggleAsync(int id)
    {
        if (await db.Testimonials.FindAsync(id) is not { } t) return NotFound();
        t.Published = !t.Published;
        await db.SaveChangesAsync();
        return await DoneAsync(t.Published ? "Testimonial shown" : "Testimonial hidden");
    }
}
