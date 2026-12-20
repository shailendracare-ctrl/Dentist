using System.ComponentModel.DataAnnotations;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages;

public class EnquiryModel(AppDb db, UserManager<AppUser> users, CaseService cases, BusinessSettings settings) : AppPage
{
    public static readonly string[] Channels = ["Email", "WhatsApp", "Phone"];
    public static readonly string[] ForWhomChoices = ["Myself", "Someone else"];
    public static readonly string[] AgeRanges = ["Under 18", "18-40", "41-60", "Over 60"];
    public static readonly string[] Urgencies = ["Within a month", "In 1-3 months", "Later"];

    public class Form
    {
        [Required, StringLength(100)] public string Name { get; set; } = "";
        [Required, StringLength(100)] public string Country { get; set; } = "";
        // Required for visitors: sign-in codes go by email. Ignored for a signed-in patient.
        [EmailAddress, StringLength(200)] public string? Email { get; set; }
        [StringLength(30)] public string? Phone { get; set; }
        [Required, Display(Name = "Contact me by")] public string PreferredChannel { get; set; } = "Email";
        [Required, StringLength(100), Display(Name = "Preferred language")] public string Language { get; set; } = "";
        [Required, StringLength(150), Display(Name = "Treatment or condition")] public string Condition { get; set; } = "";
        [Required, StringLength(2000), Display(Name = "Description of the problem")] public string Description { get; set; } = "";
        public int? DoctorId { get; set; }
        public string? Location { get; set; }
        public string? ForWhom { get; set; }
        public string? AgeRange { get; set; }
        public string? Urgency { get; set; }
        [StringLength(100)] public string? TravelWindow { get; set; }
        [StringLength(100)] public string? Companions { get; set; }
        [StringLength(100)] public string? Budget { get; set; }
        [StringLength(100)] public string? Source { get; set; }
        public bool Consent { get; set; }
    }

    [BindProperty] public Form Input { get; set; } = new();
    public long ReplyHours { get; private set; }
    public string? SignedInEmail { get; private set; }
    public List<string> Treatments { get; private set; } = [];
    public List<SelectListItem> Doctors { get; private set; } = [];
    public List<string> Locations { get; private set; } = [];
    public IEnumerable<SelectListItem> Options(IEnumerable<string> values) => values.Select(v => new SelectListItem(v, v));

    public async Task<IActionResult> OnGetAsync()
    {
        var patient = await LoadAsync();
        if (patient is not null) Input.Name = patient.FullName;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var patient = await LoadAsync();
        if (patient is null && string.IsNullOrWhiteSpace(Input.Email)) ModelState.AddModelError("Input.Email", "Enter your email address.");
        if (!Input.Consent) ModelState.AddModelError("Input.Consent", "We need your consent to contact you.");
        if (Input.PreferredChannel != "Email" && string.IsNullOrWhiteSpace(Input.Phone))
            ModelState.AddModelError("Input.Phone", "Enter a number, or choose to be contacted by email.");
        if (!ModelState.IsValid) return Page();

        // Only listed choices are stored; anything else counts as not answered.
        static string Listed(string? value, IEnumerable<string> list) => value is not null && list.Contains(value) ? value : "";
        static string Text(string? value) => value?.Trim() ?? "";
        var c = new PatientCase
        {
            Name = Text(Input.Name), Country = Text(Input.Country), Email = Text(Input.Email), Phone = Text(Input.Phone),
            PreferredChannel = Listed(Input.PreferredChannel, Channels), Language = Text(Input.Language),
            Condition = Text(Input.Condition), Description = Text(Input.Description),
            ForWhom = Listed(Input.ForWhom, ForWhomChoices), AgeRange = Listed(Input.AgeRange, AgeRanges),
            Urgency = Listed(Input.Urgency, Urgencies), TravelWindow = Text(Input.TravelWindow),
            Companions = Text(Input.Companions), Budget = Text(Input.Budget), Source = Text(Input.Source),
            PreferredDoctorId = Doctors.Any(d => d.Value == Input.DoctorId?.ToString()) ? Input.DoctorId : null,
            PreferredLocation = Listed(Input.Location, Locations),
        };
        if (!await TryAsync(async () => await cases.SubmitAsync(c, patient, BaseUrl))) return Page();
        TempData["SubmittedCode"] = c.Code;
        return RedirectToPage("EnquirySent");
    }

    /// <summary>Fills the lists, and returns the signed-in patient if there is one.</summary>
    private async Task<AppUser?> LoadAsync()
    {
        ReplyHours = await settings.GetAsync(BusinessSettings.ReplyHours);
        Treatments = await db.Treatments.Where(t => t.Published).OrderBy(t => t.Name).Select(t => t.Name).ToListAsync();
        var approved = await db.Doctors.Include(d => d.User).Include(d => d.Clinics)
            .Where(d => d.Status == DoctorStatus.Approved && !d.User.Disabled).ToListAsync();
        Doctors = [.. approved.OrderBy(d => d.User.FullName).Select(d => new SelectListItem(
            $"{d.User.FullName}, {d.Specialty} ({string.Join("; ", d.Clinics.Select(c => c.Name + ", " + c.City))})", d.Id.ToString()))];
        Locations = [.. approved.SelectMany(d => d.Clinics).Select(c => c.City).Distinct().Order()];
        if (!User.IsInRole(Roles.Patient)) return null;
        var user = await users.GetUserAsync(User);
        SignedInEmail = user?.Email;
        return user;
    }
}
