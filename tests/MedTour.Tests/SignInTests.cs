using System.Net;

namespace MedTour.Tests;

public class SignInTests
{
    [Fact]
    public async Task Staff_need_password_and_code_and_land_by_role()
    {
        using var app = new App();
        var browser = app.Browser();
        var first = await browser.PostAsync("/Account/StaffSignIn", new() { ["email"] = App.AdminEmail, ["password"] = App.Password });
        Assert.Equal("/Account/Code", first.Headers.Location?.ToString());
        // The password alone opens nothing.
        Assert.Equal(HttpStatusCode.Redirect, (await browser.GetAsync("/Admin/Users")).StatusCode);

        var code = app.LatestCode(App.AdminEmail);
        var second = await browser.PostAsync("/Account/Code", new() { ["code"] = code });
        Assert.Equal("/Admin/Users", second.Headers.Location?.ToString());
        Assert.Contains("Test Coordinator", await browser.HtmlAsync("/Admin/Users"));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/Admin/Settings")).StatusCode);
    }

    [Fact]
    public async Task A_code_works_only_once()
    {
        using var app = new App();
        var browser = app.Browser();
        await browser.PostAsync("/Account/PatientSignIn", new() { ["email"] = App.PatientEmail });
        var code = app.LatestCode(App.PatientEmail);
        var ok = await browser.PostAsync("/Account/Code", new() { ["code"] = code });
        Assert.Equal("/My", ok.Headers.Location?.ToString());

        var other = app.Browser();
        await other.PostAsync("/Account/PatientSignIn", new() { ["email"] = App.PatientEmail });
        var reused = await other.PostAsync("/Account/Code", new() { ["code"] = code });
        // A new code was sent; the old one must not sign in (unless the two happen to be equal).
        if (code != app.LatestCode(App.PatientEmail)) Assert.Equal(HttpStatusCode.OK, reused.StatusCode);
    }

    [Fact]
    public async Task Unknown_email_looks_the_same_and_is_invited_to_enquire_once()
    {
        using var app = new App();
        var response = await app.Browser().PostAsync("/Account/PatientSignIn", new() { ["email"] = "nobody@test.local" });
        Assert.Equal("/Account/Code", response.Headers.Location?.ToString());
        await app.Browser().PostAsync("/Account/PatientSignIn", new() { ["email"] = "Nobody@test.local" });
        var sent = Assert.Single(app.Outbox.Messages, m => m.To.Equals("nobody@test.local", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("/Enquiry", sent.Body);
        Assert.DoesNotContain("Your code", sent.Body);
        // Staff addresses get no such email.
        await app.Browser().PostAsync("/Account/PatientSignIn", new() { ["email"] = App.AdminEmail });
        Assert.DoesNotContain(app.Outbox.Messages, m => m.To == App.AdminEmail);
    }

    [Fact]
    public async Task A_patient_with_no_application_is_taken_to_the_enquiry_form()
    {
        using var app = new App();
        var browser = app.Browser();
        await browser.PostAsync("/Account/PatientSignIn", new() { ["email"] = App.PatientEmail });
        await browser.PostAsync("/Account/Code", new() { ["code"] = app.LatestCode(App.PatientEmail) });
        Assert.Equal("/Enquiry", (await browser.GetAsync("/My")).Headers.Location?.ToString());
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_account()
    {
        using var app = new App();
        var browser = app.Browser();
        for (var i = 0; i < 5; i++)
            await browser.PostAsync("/Account/StaffSignIn", new() { ["email"] = App.AdminEmail, ["password"] = "wrong" });
        var right = await browser.PostAsync("/Account/StaffSignIn", new() { ["email"] = App.AdminEmail, ["password"] = App.Password });
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        Assert.DoesNotContain(app.Outbox.Messages, m => m.To == App.AdminEmail);
    }

    [Fact]
    public async Task Roles_keep_people_out_of_other_areas()
    {
        using var app = new App();
        var coordinator = app.Browser();
        await coordinator.SignInStaffAsync(app, App.CoordinatorEmail);
        Assert.Equal(HttpStatusCode.OK, (await coordinator.GetAsync("/Review")).StatusCode);
        var admin = await coordinator.GetAsync("/Admin/Users");
        Assert.Contains("/Account/Denied", admin.Headers.Location?.ToString());
        Assert.Contains("/Account/PatientSignIn", (await app.Browser().GetAsync("/My")).Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await app.Browser().GetAsync("/Dev/Outbox")).StatusCode);
    }
}
