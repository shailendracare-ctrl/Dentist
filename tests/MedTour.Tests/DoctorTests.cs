using System.Net;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Tests;

public class DoctorTests
{
    private const string Email = "doc@test.local";
    private static readonly byte[] Pdf = "%PDF-1.4 test"u8.ToArray();

    private static async Task<(Browser Browser, int Id)> RegisterAsync(App app)
    {
        var browser = app.Browser();
        var response = await browser.PostAsync("/Doctor/Register", new()
        {
            ["Input.Name"] = "Dr Test", ["Input.Email"] = Email, ["Input.Phone"] = "123", ["Input.Specialty"] = "Orthopaedics",
            ["Input.ClinicName"] = "Clinic One", ["Input.City"] = "City 1", ["Input.RegistrationNumber"] = "REG-1",
            ["Input.MedicalCouncil"] = "Council", ["Input.Qualifications"] = "MBBS, MS", ["Input.Languages"] = "English",
            ["Input.Password"] = App.Password,
        });
        Assert.Equal("/Account/StaffSignIn", response.Headers.Location?.ToString());
        await browser.SignInStaffAsync(app, Email);
        return (browser, await app.DbAsync(db => db.Doctors.Select(d => d.Id).SingleAsync()));
    }

    private static Task<DoctorStatus> StatusAsync(App app) => app.DbAsync(db => db.Doctors.Select(d => d.Status).SingleAsync());

    private static async Task UploadAllAsync(Browser doctor)
    {
        foreach (var kind in Enum.GetNames<DocumentKind>())
        {
            var photo = kind == nameof(DocumentKind.Photo);
            var r = await doctor.UploadAsync("/Doctor?handler=Upload", kind, kind + (photo ? ".png" : ".pdf"),
                photo ? [0x89, 0x50, 0x4E, 0x47] : Pdf, "/Doctor");
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        }
    }

    [Fact]
    public async Task Doctor_appears_on_the_site_only_after_documents_are_checked()
    {
        using var app = new App();
        var (doctor, id) = await RegisterAsync(app);

        // Submitting without documents is refused.
        await doctor.PostAsync("/Doctor?handler=Submit", new(), "/Doctor");
        Assert.Equal(DoctorStatus.Registered, await StatusAsync(app));

        await UploadAllAsync(doctor);
        await doctor.PostAsync("/Doctor?handler=Submit", new(), "/Doctor");
        Assert.Equal(DoctorStatus.UnderReview, await StatusAsync(app));
        Assert.DoesNotContain("Dr Test", await app.Browser().HtmlAsync("/"));

        Assert.DoesNotContain("Our doctors", await doctor.HtmlAsync("/Doctor"));

        var reviewer = app.Browser();
        await reviewer.SignInStaffAsync(app, App.CoordinatorEmail);
        var page = $"/Review/Doctor/{id}";
        await reviewer.PostAsync(page, new() { ["decision"] = "Approved" });
        Assert.Equal(DoctorStatus.UnderReview, await StatusAsync(app)); // licence not confirmed

        await reviewer.PostAsync(page, new() { ["decision"] = "Approved", ["licenceChecked"] = "true" });
        Assert.Equal(DoctorStatus.Approved, await StatusAsync(app));
        Assert.Contains("Dr Test", await app.Browser().HtmlAsync("/"));
        Assert.DoesNotContain("Dr Test", await app.Browser().HtmlAsync("/?specialty=Cardiology"));
        var history = await app.DbAsync(db => db.DoctorReviews.OrderByDescending(r => r.Id).FirstAsync());
        Assert.Equal("coord@test.local", history.ByName);

        // Changing credentials needs approval again.
        await doctor.PostAsync("/Doctor/Profile", new()
        {
            ["Input.Specialty"] = "Cardiology", ["Input.RegistrationNumber"] = "REG-1", ["Input.MedicalCouncil"] = "Council",
            ["Input.Qualifications"] = "MBBS, MS", ["Input.Languages"] = "English",
        });
        Assert.Equal(DoctorStatus.UnderReview, await StatusAsync(app));
        Assert.DoesNotContain("Dr Test", await app.Browser().HtmlAsync("/"));
    }

    [Fact]
    public async Task Documents_are_private_and_only_real_pdfs_or_images_are_accepted()
    {
        using var app = new App();
        var (doctor, _) = await RegisterAsync(app);

        var bad = await doctor.UploadAsync("/Doctor?handler=Upload", "Degree", "x.pdf", "<script>"u8.ToArray(), "/Doctor");
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        Assert.Equal(0, await app.DbAsync(db => db.Documents.CountAsync()));

        await doctor.UploadAsync("/Doctor?handler=Upload", "Degree", "degree.pdf", Pdf, "/Doctor");
        var url = "/documents/" + await app.DbAsync(db => db.Documents.Select(d => d.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.OK, (await doctor.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await app.Browser().GetAsync(url)).StatusCode);

        var patient = app.Browser();
        await patient.PostAsync("/Account/PatientSignIn", new() { ["email"] = App.PatientEmail });
        await patient.PostAsync("/Account/Code", new() { ["code"] = app.LatestCode(App.PatientEmail) });
        Assert.Equal(HttpStatusCode.NotFound, (await patient.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Added_coordinator_sets_a_password_from_the_emailed_link()
    {
        using var app = new App();
        var admin = app.Browser();
        await admin.SignInStaffAsync(app, App.AdminEmail);
        await admin.PostAsync("/Admin/Users?handler=Add",
            new() { ["name"] = "New Coord", ["email"] = "new@test.local", ["role"] = "Coordinator" }, "/Admin/Users");

        var link = new Uri(app.Outbox.Messages.Last(m => m.To == "new@test.local").Body.Split("here: ")[1]);
        var query = System.Web.HttpUtility.ParseQueryString(link.Query);
        var coordinator = app.Browser();
        await coordinator.PostAsync("/Account/SetPassword",
            new() { ["userId"] = query["userId"]!, ["token"] = query["token"]!, ["password"] = App.Password }, link.PathAndQuery);
        await coordinator.SignInStaffAsync(app, "new@test.local");
    }
}
