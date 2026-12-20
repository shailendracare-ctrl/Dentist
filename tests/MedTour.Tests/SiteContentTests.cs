using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Tests;

public class SiteContentTests
{
    [Fact]
    public async Task Admin_content_appears_on_the_front_page_only_once_entered()
    {
        using var app = new App();
        var visitor = app.Browser();
        var before = await visitor.HtmlAsync("/");
        Assert.DoesNotContain("Contact us", before);
        Assert.DoesNotContain("<video", before);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/media/video")).StatusCode);

        var admin = app.Browser();
        await admin.SignInStaffAsync(app, App.AdminEmail);
        await admin.PostAsync("/Admin/Content?handler=Contacts", new() { ["phone"] = "000 111" }, "/Admin/Content");
        var words = new Dictionary<string, string> { ["name"] = "Pat", ["country"] = "Kenya", ["text"] = "Sample words" };
        await admin.PostAsync("/Admin/Content?handler=Testimonial", new(words), "/Admin/Content");
        Assert.Equal(0, await app.DbAsync(db => db.Testimonials.CountAsync())); // no consent ticked
        words["consent"] = "true";
        await admin.PostAsync("/Admin/Content?handler=Testimonial", words, "/Admin/Content");

        await admin.PostAsync("/Admin/Content?handler=Treatment",
            new() { ["name"] = "Knee replacement", ["specialty"] = "Orthopaedics", ["description"] = "d" }, "/Admin/Content");
        Assert.DoesNotContain("Doctor reviews", await admin.HtmlAsync("/")); // staff links stay off the front page
        Assert.Contains("Doctor reviews", await admin.HtmlAsync("/Admin/Content"));

        var after = await visitor.HtmlAsync("/");
        Assert.Contains("Knee replacement", after);
        Assert.Contains("000 111", after);
        Assert.Contains("Sample words", after);
    }

    [Fact]
    public async Task The_sample_video_is_loaded_once_and_stays_removed()
    {
        using var app = new App();
        using var demo = app.WithWebHostBuilder(b => b.UseSetting("Seed:DemoVideo", "true"));
        var browser = new Browser(demo.CreateClient(new() { AllowAutoRedirect = false }));
        Assert.Contains("/media/video", await browser.HtmlAsync("/"));
        Assert.Equal("video/webm", (await browser.GetAsync("/media/video")).Content.Headers.ContentType?.MediaType);
        using var scope = demo.Services.CreateScope();
        var site = scope.ServiceProvider.GetRequiredService<MedTour.Web.Services.SiteContent>();
        await site.SetVideoAsync("", "");
        await MedTour.Web.Data.Seed.RunAsync(scope.ServiceProvider, demo.Services.GetRequiredService<IConfiguration>());
        Assert.Null(await site.VideoAsync());
    }

    [Fact]
    public async Task A_doctor_needs_no_photo_to_be_listed()
    {
        using var app = new App();
        var id = await ShortlistTests.DoctorAsync(app, "plain@test.local", "Dr. Asha Verma");
        await app.DbAsync(async db => db.Documents.Where(d => d.Kind == DocumentKind.Photo).ExecuteDelete());
        var home = await app.Browser().HtmlAsync("/");
        Assert.Contains(">AV</div>", home);
        Assert.DoesNotContain($"/media/doctor/{id}", home);
        var doctor = await app.DbAsync(db => db.Doctors.Include(d => d.Documents).SingleAsync());
        Assert.DoesNotContain(DocumentKind.Photo, MedTour.Web.Services.DoctorService.Missing(doctor));
    }

    [Fact]
    public async Task Doctor_photo_must_be_a_picture_and_is_private_until_approval()
    {
        using var app = new App();
        var doctor = app.Browser();
        await doctor.PostAsync("/Doctor/Register", new()
        {
            ["Input.Name"] = "Dr Photo", ["Input.Email"] = "photo@test.local", ["Input.Phone"] = "1", ["Input.Specialty"] = "S",
            ["Input.ClinicName"] = "C", ["Input.City"] = "T", ["Input.RegistrationNumber"] = "R", ["Input.MedicalCouncil"] = "M",
            ["Input.Qualifications"] = "Q", ["Input.Languages"] = "L", ["Input.Password"] = App.Password,
        });
        await doctor.SignInStaffAsync(app, "photo@test.local");
        await doctor.UploadAsync("/Doctor?handler=Upload", "Photo", "p.jpg", "%PDF-1.4"u8.ToArray(), "/Doctor");
        Assert.Equal(0, await app.DbAsync(db => db.Documents.CountAsync()));

        await doctor.UploadAsync("/Doctor?handler=Upload", "Photo", "p.png", [0x89, 0x50, 0x4E, 0x47, 1, 2], "/Doctor");
        var id = await app.DbAsync(db => db.Doctors.Select(d => d.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await app.Browser().GetAsync($"/media/doctor/{id}")).StatusCode);

        await app.DbAsync(db => db.Doctors.ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DoctorStatus.Approved)));
        Assert.Equal(HttpStatusCode.OK, (await app.Browser().GetAsync($"/media/doctor/{id}")).StatusCode);
    }

    [Fact]
    public async Task Admin_adds_a_treatment_with_a_picture_and_deletes_it()
    {
        using var app = new App();
        var admin = app.Browser();
        await admin.SignInStaffAsync(app, App.AdminEmail);
        await admin.PostAsync("/Admin/Content?handler=Treatment",
            new() { ["name"] = "Heart care", ["specialty"] = "Cardiology", ["description"] = "d" }, "/Admin/Content");
        var id = await app.DbAsync(db => db.Treatments.Select(t => t.Id).SingleAsync());
        await admin.UploadAsync($"/Admin/Content?handler=TreatmentPhoto&id={id}", "x", "p.png", [0x89, 0x50, 0x4E, 0x47, 1], "/Admin/Content", "photo");
        Assert.Equal(HttpStatusCode.OK, (await app.Browser().GetAsync($"/media/treatment/{id}")).StatusCode);

        await admin.PostAsync($"/Admin/Content?handler=DeleteTreatment&id={id}", new(), "/Admin/Content");
        Assert.DoesNotContain("Heart care", await app.Browser().HtmlAsync("/"));
        Assert.Equal(HttpStatusCode.NotFound, (await app.Browser().GetAsync($"/media/treatment/{id}")).StatusCode);
    }

    [Fact]
    public async Task Hiding_a_specialtys_only_treatment_hides_its_doctors_and_their_hospital()
    {
        using var app = new App();
        await app.DbAsync(async db =>
        {
            var user = new AppUser { Id = "d1", UserName = "d1@test.local", FullName = "Dr Hidden" };
            db.Users.Add(user);
            db.Doctors.Add(new DoctorProfile { UserId = user.Id, Specialty = "Cardiology", Status = DoctorStatus.Approved,
                Clinics = [new Clinic { Name = "Only Hospital", City = "C" }] });
            db.Treatments.Add(new Treatment { Name = "Heart care", Specialty = "cardiology", Description = "d" });
            return await db.SaveChangesAsync();
        });
        var visitor = app.Browser();
        var shown = await visitor.HtmlAsync("/");
        Assert.Contains("Dr Hidden", shown);
        Assert.Contains("Only Hospital", shown);

        var admin = app.Browser();
        await admin.SignInStaffAsync(app, App.AdminEmail);
        var id = await app.DbAsync(db => db.Treatments.Select(t => t.Id).SingleAsync());
        await admin.PostAsync($"/Admin/Content?handler=ToggleTreatment&id={id}", new(), "/Admin/Content");

        var after = await visitor.HtmlAsync("/");
        Assert.DoesNotContain("Dr Hidden", after);
        Assert.DoesNotContain("Only Hospital", after);
    }

    [Fact]
    public async Task A_patient_photo_is_public_only_while_the_testimonial_is_shown()
    {
        using var app = new App();
        var admin = app.Browser();
        await admin.SignInStaffAsync(app, App.AdminEmail);
        await admin.PostAsync("/Admin/Content?handler=Testimonial",
            new() { ["name"] = "Pat", ["country"] = "Kenya", ["text"] = "Words", ["consent"] = "true" }, "/Admin/Content");
        var id = await app.DbAsync(db => db.Testimonials.Select(t => t.Id).SingleAsync());
        await admin.UploadAsync($"/Admin/Content?handler=TestimonialPhoto&id={id}", "x", "p.png", [0x89, 0x50, 0x4E, 0x47, 1], "/Admin/Content", "photo");
        var url = $"/media/testimonial/{id}";
        Assert.Equal(HttpStatusCode.OK, (await app.Browser().GetAsync(url)).StatusCode);

        await admin.PostAsync($"/Admin/Content?handler=Toggle&id={id}", new(), "/Admin/Content");
        Assert.Equal(HttpStatusCode.NotFound, (await app.Browser().GetAsync(url)).StatusCode);

        await admin.PostAsync($"/Admin/Content?handler=DeleteTestimonial&id={id}", new(), "/Admin/Content");
        Assert.Equal(0, await app.DbAsync(db => db.Testimonials.CountAsync()));
    }
}
