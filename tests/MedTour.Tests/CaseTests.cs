using System.Net;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Tests;

public class CaseTests
{
    private const string Visitor = "visitor@test.local";
    private static readonly byte[] Pdf = "%PDF-1.4 test"u8.ToArray();

    private static Dictionary<string, string> Enquiry(string email = Visitor) => new()
    {
        ["Input.Name"] = "Ada Visitor", ["Input.Country"] = "Nigeria", ["Input.Language"] = "English", ["Input.Email"] = email,
        ["Input.PreferredChannel"] = "Email", ["Input.Condition"] = "Knee pain", ["Input.Description"] = "Two years of knee pain",
        ["Input.Consent"] = "true",
    };

    private static async Task<string> SubmitAsync(App app, Browser browser, string email = Visitor)
    {
        var response = await browser.PostAsync("/Enquiry", Enquiry(email));
        Assert.Equal("/EnquirySent", response.Headers.Location?.ToString());
        return await app.DbAsync(async db => (await db.Cases.OrderByDescending(c => c.Id).FirstAsync()).Code);
    }

    private static async Task<Browser> PatientAsync(App app, string email)
    {
        var browser = app.Browser();
        await browser.PostAsync("/Account/PatientSignIn", new() { ["email"] = email });
        await browser.PostAsync("/Account/Code", new() { ["code"] = app.LatestCode(email) });
        return browser;
    }

    [Fact]
    public async Task An_enquiry_needs_no_account_and_gives_an_id_the_patient_can_follow()
    {
        using var app = new App();
        var visitor = app.Browser();
        var code = await SubmitAsync(app, visitor);
        Assert.Matches(@"^MT-\d\d-[2-9A-HJKMNP-Z]{6}$", code);
        Assert.Contains(code, await visitor.HtmlAsync("/EnquirySent"));
        Assert.Contains(app.Outbox.Messages, m => m.To == Visitor && m.Body.Contains(code));
        // The ID alone opens nothing.
        Assert.Contains("/Account/PatientSignIn", (await app.Browser().GetAsync($"/My/Case/{code}")).Headers.Location?.ToString());

        var patient = await PatientAsync(app, Visitor);
        Assert.Contains("Knee pain", await patient.HtmlAsync($"/My/Case/{code}"));
        var other = await PatientAsync(app, App.PatientEmail);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/My/Case/{code}")).StatusCode);
    }

    [Fact]
    public async Task An_enquiry_without_consent_or_email_is_refused()
    {
        using var app = new App();
        var fields = Enquiry("");
        fields.Remove("Input.Consent");
        var response = await app.Browser().PostAsync("/Enquiry", fields);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, await app.DbAsync(db => db.Cases.CountAsync()));
    }

    [Fact]
    public async Task One_email_cannot_be_flooded_with_enquiries()
    {
        using var app = new App();
        for (var i = 0; i < 3; i++) await SubmitAsync(app, app.Browser());
        var fourth = await app.Browser().PostAsync("/Enquiry", Enquiry());
        Assert.Equal(HttpStatusCode.OK, fourth.StatusCode);
        Assert.Equal(3, await app.DbAsync(db => db.Cases.CountAsync()));
    }

    [Fact]
    public async Task Coordinator_and_patient_exchange_messages_and_notes_stay_internal()
    {
        using var app = new App();
        var code = await SubmitAsync(app, app.Browser());
        var coordinator = app.Browser();
        await coordinator.SignInStaffAsync(app, App.CoordinatorEmail);
        var staffUrl = $"/Staff/Case/{code}";
        Assert.Contains(code, await coordinator.HtmlAsync("/Staff"));

        await coordinator.PostAsync(staffUrl + "?handler=RequestReports", new(), staffUrl);
        await coordinator.PostAsync(staffUrl + "?handler=Message", new() { ["body"] = "Secret call note", ["note"] = "true" }, staffUrl);
        await coordinator.PostAsync(staffUrl + "?handler=Message", new() { ["body"] = "Hello Ada" }, staffUrl);

        var alert = app.Outbox.Messages.Last(m => m.To == Visitor && m.Subject.StartsWith("New message"));
        Assert.DoesNotContain("Hello Ada", alert.Body);
        var patient = await PatientAsync(app, Visitor);
        var page = await patient.HtmlAsync($"/My/Case/{code}");
        Assert.Contains("Hello Ada", page);
        Assert.Contains("Awaiting reports", page);
        Assert.DoesNotContain("Secret call note", page);
        Assert.DoesNotContain(App.CoordinatorEmail, page);

        await patient.PostAsync($"/My/Case/{code}?handler=Message", new() { ["body"] = "A question" }, $"/My/Case/{code}");
        Assert.Contains("1 unread", await coordinator.HtmlAsync("/Staff"));
        Assert.Contains("A question", await coordinator.HtmlAsync(staffUrl));
        Assert.DoesNotContain("1 unread", await coordinator.HtmlAsync("/Staff"));
    }

    [Fact]
    public async Task Reports_need_consent_and_open_only_for_the_patient_and_staff()
    {
        using var app = new App();
        var code = await SubmitAsync(app, app.Browser());
        var patient = await PatientAsync(app, Visitor);
        var url = $"/My/Case/{code}";

        await patient.UploadAsync(url + "?handler=Upload", "", "scan.pdf", Pdf, url);
        Assert.Equal(0, await app.DbAsync(db => db.CaseReports.CountAsync()));

        var form = await patient.PostAsync(url + "?handler=Message", new() { ["body"] = "hi" }, url);
        Assert.Equal(HttpStatusCode.Redirect, form.StatusCode);
        var coordinator = app.Browser();
        await coordinator.SignInStaffAsync(app, App.CoordinatorEmail);
        var staffUrl = $"/Staff/Case/{code}";
        await coordinator.UploadAsync(staffUrl + "?handler=Upload&consent=true", "", "scan.pdf", Pdf, staffUrl);
        var id = await app.DbAsync(async db => (await db.CaseReports.SingleAsync()).Id);
        Assert.Contains("Reports received", await patient.HtmlAsync(url));
        Assert.Contains("Reports received", await coordinator.HtmlAsync("/Staff"));
        // Asking again waits for a new file.
        await coordinator.PostAsync(staffUrl + "?handler=RequestReports", new(), staffUrl);
        Assert.Contains("Awaiting reports", await patient.HtmlAsync(url));

        Assert.Equal(HttpStatusCode.OK, (await patient.GetAsync($"/reports/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await coordinator.GetAsync($"/reports/{id}")).StatusCode);
        var other = await PatientAsync(app, App.PatientEmail);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/reports/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await app.Browser().GetAsync($"/reports/{id}")).StatusCode);
        Assert.True(await app.DbAsync(db => db.Audit.AnyAsync(a => a.Action.Contains("opened report"))));
    }

    [Fact]
    public async Task Closing_needs_a_reason_and_reopening_keeps_the_id()
    {
        using var app = new App();
        var code = await SubmitAsync(app, app.Browser());
        var coordinator = app.Browser();
        await coordinator.SignInStaffAsync(app, App.CoordinatorEmail);
        var url = $"/Staff/Case/{code}";
        Task<CaseState> State() => app.DbAsync(async db => (await db.Cases.SingleAsync()).State);

        await coordinator.PostAsync(url + "?handler=Close", new() { ["reason"] = " " }, url);
        Assert.Equal(CaseState.NewEnquiry, await State());
        await coordinator.PostAsync(url + "?handler=Close", new() { ["reason"] = "Not proceeding" }, url);
        Assert.Equal(CaseState.Closed, await State());
        await coordinator.PostAsync(url + "?handler=Reopen", new(), url);
        Assert.Equal(CaseState.NewEnquiry, await State());
        Assert.Equal(code, await app.DbAsync(async db => (await db.Cases.SingleAsync()).Code));
    }
}
