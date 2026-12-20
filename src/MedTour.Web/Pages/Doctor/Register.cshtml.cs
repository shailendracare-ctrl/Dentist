using System.ComponentModel.DataAnnotations;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Doctor;

public class RegisterModel(AppDb db, UserManager<AppUser> users, Accounts accounts, DoctorService doctors, IEmailSender email) : AppPage
{
    public class Form
    {
        [Required, StringLength(100)] public string Name { get; set; } = "";
        [Required, EmailAddress, StringLength(200)] public string Email { get; set; } = "";
        [Required, StringLength(30)] public string Phone { get; set; } = "";
        [Required, StringLength(100)] public string Specialty { get; set; } = "";
        [Required, StringLength(150)] public string ClinicName { get; set; } = "";
        [Required, StringLength(100)] public string City { get; set; } = "";
        [Required, StringLength(50), Display(Name = "Registration number")] public string RegistrationNumber { get; set; } = "";
        [Required, StringLength(150), Display(Name = "Medical council")] public string MedicalCouncil { get; set; } = "";
        [Required, StringLength(300)] public string Qualifications { get; set; } = "";
        [Required, StringLength(200)] public string Languages { get; set; } = "";
        [Required] public string Password { get; set; } = "";
    }

    [BindProperty] public Form Input { get; set; } = new();

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        if (await users.FindByEmailAsync(Input.Email.Trim()) is { } existing)
        {
            // Same answer as a new sign-up: the page must not reveal who already has an account.
            await email.SendAsync(existing.Email!, "You already have a MedTour account", "Sign in, or use 'Forgot password'.");
        }
        else
        {
            var created = await TryAsync(async () =>
            {
                // All or nothing: an account without a doctor profile would be stuck.
                await using var tx = await db.Database.BeginTransactionAsync();
                var user = await accounts.CreateAsync(Input.Name, Input.Email, Input.Phone, Roles.Doctor, Input.Password);
                db.Doctors.Add(new DoctorProfile
                {
                    UserId = user.Id, Specialty = Input.Specialty.Trim(), RegistrationNumber = Input.RegistrationNumber.Trim(),
                    MedicalCouncil = Input.MedicalCouncil.Trim(), Qualifications = Input.Qualifications.Trim(),
                    Languages = Input.Languages.Trim(), Clinics = [await doctors.ClinicAsync(Input.ClinicName, Input.City)],
                });
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            });
            if (!created) return Page();
        }
        Notice = "Thank you. Sign in to upload your documents.";
        return RedirectToPage("/Account/StaffSignIn");
    }
}
