using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages;

public class IndexModel(AppDb db, SiteContent site, BusinessSettings settings) : AppPage
{
    [BindProperty(SupportsGet = true)] public string? Specialty { get; set; }

    [BindProperty(SupportsGet = true)] public int? Treatment { get; set; }
    /// <summary>The treatment the doctors are filtered by, if any.</summary>
    public Treatment? Chosen { get; private set; }

    public List<string> Specialties { get; private set; } = [];
    public List<DoctorProfile> Doctors { get; private set; } = [];
    /// <summary>Every listed doctor, whatever the filter.</summary>
    public List<DoctorProfile> AllDoctors { get; private set; } = [];
    public List<Clinic> Clinics { get; private set; } = [];
    public List<Treatment> Treatments { get; private set; } = [];
    public List<Testimonial> Testimonials { get; private set; } = [];
    public Contacts Contacts { get; private set; } = null!;
    public bool HasVideo { get; private set; }

    public async Task OnGetAsync()
    {
        var approved = await db.Doctors.Include(d => d.User).Include(d => d.Clinics).Include(d => d.Documents)
            .Include(d => d.Treatments).ThenInclude(t => t.Treatment).AsSplitQuery()
            .Where(d => d.Status == DoctorStatus.Approved && !d.User.Disabled)
            .OrderBy(d => d.User.FullName).ToListAsync();

        // A specialty whose treatments are all hidden is off the front page, and so are its doctors and
        // any hospital left without a doctor. A specialty with no treatment at all is not affected.
        var treatments = await db.Treatments.OrderBy(t => t.Id).ToListAsync();
        var hidden = treatments.GroupBy(t => t.Specialty, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.All(t => !t.Published)).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        approved = [.. approved.Where(d => !hidden.Contains(d.Specialty))];
        AllDoctors = approved;
        Specialties = [.. approved.Select(d => d.Specialty).Distinct().Order()];
        Doctors = [.. approved.Where(d => Specialty == null || string.Equals(d.Specialty, Specialty, StringComparison.OrdinalIgnoreCase))];
        Chosen = treatments.FirstOrDefault(t => t.Id == Treatment && t.Published);
        if (Chosen is not null) Doctors = [.. Doctors.Where(d => d.Treatments.Any(x => x.Confirmed && x.TreatmentId == Chosen.Id))];
        // Only clinics where a patient can actually be treated.
        Clinics = [.. approved.SelectMany(d => d.Clinics).Distinct().OrderBy(c => c.City).ThenBy(c => c.Name)];
        Treatments = [.. treatments.Where(t => t.Published)];
        var count = (int)await settings.GetAsync(BusinessSettings.TestimonialsShown);
        Testimonials = await db.Testimonials.Where(t => t.Published).OrderByDescending(t => t.Id).Take(count).ToListAsync();
        Contacts = await site.ContactsAsync();
        HasVideo = await site.VideoAsync() is not null;
    }
}
