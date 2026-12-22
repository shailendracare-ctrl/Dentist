using System.ComponentModel.DataAnnotations;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Doctor;

public class ProfileModel(DoctorService doctors, AppDb db) : AppPage
{
    public class Form
    {
        [Required, StringLength(100)] public string Specialty { get; set; } = "";
        [Required, StringLength(50)] public string RegistrationNumber { get; set; } = "";
        [Required, StringLength(150)] public string MedicalCouncil { get; set; } = "";
        [Required, StringLength(300)] public string Qualifications { get; set; } = "";
        [Required, StringLength(200)] public string Languages { get; set; } = "";
        [StringLength(1000)] public string? Bio { get; set; }
    }

    [BindProperty] public Form Input { get; set; } = new();
    public List<Clinic> Clinics { get; private set; } = [];
    public List<Treatment> Choices { get; private set; } = [];
    public List<DoctorTreatment> Ticked { get; private set; } = [];

    private async Task<DoctorProfile> LoadAsync()
    {
        var d = await doctors.ForUserAsync(User.ToActor().Id);
        Clinics = d.Clinics;
        Ticked = d.Treatments;
        Choices = await db.Treatments.OrderBy(t => t.Specialty).ThenBy(t => t.Name).ToListAsync();
        return d;
    }

    public async Task OnGetAsync()
    {
        var d = await LoadAsync();
        Input = new Form
        {
            Specialty = d.Specialty, RegistrationNumber = d.RegistrationNumber, MedicalCouncil = d.MedicalCouncil,
            Qualifications = d.Qualifications, Languages = d.Languages, Bio = d.Bio,
        };
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var d = await LoadAsync();
        if (!ModelState.IsValid) return Page();
        await doctors.UpdateDetailsAsync(d, new(Input.Specialty.Trim(), Input.RegistrationNumber.Trim(), Input.MedicalCouncil.Trim(),
            Input.Languages.Trim(), Input.Qualifications.Trim(), Input.Bio?.Trim() ?? ""), User.ToActor());
        Notice = "Saved.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostTreatmentsAsync(List<int> treatments)
    {
        await doctors.ClaimTreatmentsAsync(await LoadAsync(), treatments);
        Notice = "Saved. New treatments show once a coordinator confirms them.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostClinicAsync(string? name, string? city)
    {
        var d = await LoadAsync();
        if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(city) && name.Length <= 150 && city.Length <= 100)
        {
            var clinic = await doctors.ClinicAsync(name, city);
            if (!d.Clinics.Contains(clinic)) d.Clinics.Add(clinic);
            await db.SaveChangesAsync();
        }
        return RedirectToPage();
    }
}
