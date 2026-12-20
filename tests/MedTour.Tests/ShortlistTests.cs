using System.Net;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedTour.Tests;

public class ShortlistTests
{
    private const string Visitor = "visitor@test.local";

    internal static async Task<int> DoctorAsync(App app, string email, string name)
    {
        using var scope = app.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<Accounts>().CreateAsync(name, email, null, Roles.Doctor, App.Password);
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var doctor = db.Doctors.Add(new DoctorProfile { UserId = user.Id, Specialty = "Orthopaedics", Status = DoctorStatus.Approved }).Entity;
        await db.SaveChangesAsync();
        return doctor.Id;
    }

    /// <summary>An enquiry with a report and, unless refused, consent to share it.</summary>
    internal static async Task<(string Code, Browser Patient, Browser Coordinator)> CaseAsync(App app, bool consent = true)
    {
        await app.Browser().PostAsync("/Enquiry", new()
        {
            ["Input.Name"] = "Ada Visitor", ["Input.Country"] = "Nigeria", ["Input.Language"] = "English", ["Input.Email"] = Visitor,
            ["Input.PreferredChannel"] = "Email", ["Input.Condition"] = "Knee pain", ["Input.Description"] = "Pain",
            ["Input.Consent"] = "true",
        });
        var code = await app.DbAsync(async db => (await db.Cases.SingleAsync()).Code);
        var patient = app.Browser();
        await patient.PostAsync("/Account/PatientSignIn", new() { ["email"] = Visitor });
        await patient.PostAsync("/Account/Code", new() { ["code"] = app.LatestCode(Visitor) });
        var url = $"/My/Case/{code}";
        await patient.UploadAsync(url + "?handler=Upload&consent=true", "", "scan.pdf", "%PDF-1.4"u8.ToArray(), url);
        if (consent) await patient.PostAsync(url + "?handler=Consent", new() { ["consent"] = "true" }, url);
        var coordinator = app.Browser();
        await coordinator.SignInStaffAsync(app, App.CoordinatorEmail);
        return (code, patient, coordinator);
    }

    internal static Task<HttpResponseMessage> StaffAsync(Browser b, string code, string handler, Dictionary<string, string> fields) =>
        b.PostAsync($"/Staff/Case/{code}?handler={handler}", fields, $"/Staff/Case/{code}");

    internal static Task<HttpResponseMessage> AddAsync(Browser b, string code, int doctor) =>
        StaffAsync(b, code, "AddDoctor", new() { ["doctorId"] = $"{doctor}", ["reason"] = "Knee specialist", ["summary"] = "Knee, two years" });

    internal static Task<CaseState> StateAsync(App app) => app.DbAsync(async db => (await db.Cases.SingleAsync()).State);

    [Fact]
    public async Task Without_consent_nothing_is_shared()
    {
        using var app = new App();
        var doctor = await DoctorAsync(app, "a@test.local", "Dr A");
        var (code, _, coordinator) = await CaseAsync(app, consent: false);
        await AddAsync(coordinator, code, doctor);
        Assert.Equal(0, await app.DbAsync(db => db.Shortlist.CountAsync()));
    }

    [Fact]
    public async Task Opinions_reach_the_patient_who_chooses_and_pays()
    {
        using var app = new App();
        var a = await DoctorAsync(app, "a@test.local", "Dr Ada Alpha");
        var b = await DoctorAsync(app, "b@test.local", "Dr Bo Beta");
        var (code, patient, coordinator) = await CaseAsync(app);
        var report = await app.DbAsync(async db => (await db.CaseReports.SingleAsync()).Id);
        var doctorA = app.Browser();
        await doctorA.SignInStaffAsync(app, "a@test.local");
        var docUrl = $"/Doctor/Case/{code}";
        // Not shortlisted yet: the case and its files do not exist for this doctor.
        Assert.Equal(HttpStatusCode.NotFound, (await doctorA.GetAsync(docUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctorA.GetAsync($"/reports/{report}")).StatusCode);

        await AddAsync(coordinator, code, a);
        await AddAsync(coordinator, code, b);
        Assert.Equal(CaseState.DoctorReview, await StateAsync(app));
        var seen = await doctorA.HtmlAsync(docUrl);
        Assert.Contains("Knee, two years", seen);
        Assert.DoesNotContain("Ada Visitor", seen);
        Assert.DoesNotContain(Visitor, seen);
        Assert.Equal(HttpStatusCode.OK, (await doctorA.GetAsync($"/reports/{report}")).StatusCode);

        // A fee above the admin's limit is refused.
        Dictionary<string, string> Answer(string fee) => new() { ["opinion"] = "Replace the knee", ["quote"] = "4500.50", ["fee"] = fee };
        await doctorA.PostAsync(docUrl + "?handler=Opinion", Answer("500"), docUrl);
        Assert.Null(await app.DbAsync(async db => (await db.Shortlist.FirstAsync()).RespondedAt));
        await doctorA.PostAsync(docUrl + "?handler=Opinion", Answer("40"), docUrl);
        Assert.Equal(450_050, await app.DbAsync(async db => (await db.Shortlist.FirstAsync(e => e.DoctorProfileId == a)).QuoteUsdMinor));

        var doctorB = app.Browser();
        await doctorB.SignInStaffAsync(app, "b@test.local");
        Assert.DoesNotContain("Replace the knee", await doctorB.HtmlAsync(docUrl));
        await doctorB.PostAsync(docUrl + "?handler=Message", new() { ["body"] = "Doctor only words" }, docUrl);

        var myUrl = $"/My/Case/{code}";
        Assert.DoesNotContain("Replace the knee", await patient.HtmlAsync(myUrl));
        await StaffAsync(coordinator, code, "Release", new() { ["recommendation"] = "We suggest Dr Alpha" });
        var options = await patient.HtmlAsync(myUrl);
        Assert.Contains("Replace the knee", options);
        Assert.Contains("US$4,500.5", options);
        Assert.DoesNotContain("Dr Bo Beta", options);
        Assert.DoesNotContain("Doctor only words", options);

        var entry = await app.DbAsync(async db => (await db.Shortlist.SingleAsync(e => e.DoctorProfileId == a)).Id);
        await patient.PostAsync(myUrl + $"?handler=Choose&entryId={entry}", new(), myUrl);
        Assert.Equal(CaseState.AwaitingConsultFee, await StateAsync(app));
        // The doctor not chosen loses access.
        Assert.Equal(HttpStatusCode.NotFound, (await doctorB.GetAsync(docUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctorB.GetAsync($"/reports/{report}")).StatusCode);

        await StaffAsync(coordinator, code, "Fee", new() { ["reference"] = "TXN-1" });
        Assert.Equal(CaseState.DoctorChosen, await StateAsync(app));
        await StaffAsync(coordinator, code, "Back", new() { ["reason"] = "Doctor cancelled" });
        Assert.Equal(CaseState.OptionsPresented, await StateAsync(app));
        Assert.True(await app.DbAsync(db => db.Cases.AnyAsync(c => c.ChosenEntryId == null && c.Events.Any(e => e.Note.Contains("refund")))));
    }

    [Fact]
    public async Task The_shortlist_has_the_admins_size_limit()
    {
        using var app = new App();
        var doctors = new List<int>();
        for (var i = 0; i < 4; i++) doctors.Add(await DoctorAsync(app, $"d{i}@test.local", $"Dr {i}"));
        var (code, _, coordinator) = await CaseAsync(app);
        foreach (var d in doctors) await AddAsync(coordinator, code, d);
        Assert.Equal(3, await app.DbAsync(db => db.Shortlist.CountAsync()));
    }
}
