using System.Net;
using System.Text.RegularExpressions;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Tests;

public class FormTests
{
    private static readonly byte[] Pdf = "%PDF-1.4 test"u8.ToArray();

    private static async Task<int> TreatmentAsync(App app) => await app.DbAsync(async db =>
    {
        var t = db.Treatments.Add(new Treatment { Name = "Knee care", Specialty = "Orthopaedics", Description = "Knees" }).Entity;
        await db.SaveChangesAsync();
        return t.Id;
    });

    private static async Task<string> Token(Browser browser, string page) =>
        Regex.Match(await (await browser.GetAsync(page)).Content.ReadAsStringAsync(),
            "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;

    private static async Task<HttpResponseMessage> MultipartAsync(Browser b, string url, string page, Dictionary<string, string> fields,
        string? fileField = null, byte[]? file = null, string fileName = "")
    {
        var body = new MultipartFormDataContent { { new StringContent(await Token(b, page)), "__RequestVerificationToken" } };
        foreach (var (key, value) in fields) body.Add(new StringContent(value), key);
        if (file is not null) body.Add(new ByteArrayContent(file), fileField!, fileName);
        return await b.Http.PostAsync(url, body);
    }

    [Fact]
    public async Task The_coordinator_builds_and_sends_a_form_and_the_patient_fills_it_in()
    {
        using var app = new App();
        var treatment = await TreatmentAsync(app);
        var (code, patient, coordinator) = await ShortlistTests.CaseAsync(app);
        // The enquiry itself offers no treatment to choose.
        Assert.DoesNotContain("<datalist", await app.Browser().HtmlAsync("/Enquiry"));

        var url = $"/Staff/Forms?treatment={treatment}";
        var save = url + "&handler=Save";
        await MultipartAsync(coordinator, save, url, new() { ["text"] = "Read this first", ["kind"] = "Information" }, "file", Pdf, "prepare.pdf");
        await coordinator.PostAsync(save, new() { ["text"] = "Which knee?", ["kind"] = "Choice", ["options"] = "Left\nRight", ["required"] = "true" }, url);
        await coordinator.PostAsync(save, new() { ["text"] = "Attach your X-ray", ["kind"] = "File", ["required"] = "true" }, url);
        var refused = await coordinator.PostAsync(save, new() { ["text"] = "One choice", ["kind"] = "Choice", ["options"] = "Only" }, url);
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Equal(3, await app.DbAsync(db => db.FormQuestions.CountAsync()));

        await ShortlistTests.StaffAsync(coordinator, code, "SendForm", new() { ["treatmentId"] = $"{treatment}" });
        var form = await app.DbAsync(db => db.CaseForms.Include(f => f.Items).SingleAsync());
        var items = form.Items.OrderBy(i => i.Id).ToList();
        // Later edits do not reach a form already sent, and its file stays.
        var questions = await app.DbAsync(db => db.FormQuestions.OrderBy(q => q.Position).Select(q => q.Id).ToListAsync());
        await coordinator.PostAsync($"{url}&handler=Delete&id={questions[0]}", new(), url);
        await coordinator.PostAsync(save, new() { ["id"] = $"{questions[1]}", ["text"] = "Which side?", ["kind"] = "ShortText" }, url);

        var myUrl = $"/My/Case/{code}";
        var page = await patient.HtmlAsync(myUrl);
        Assert.Contains("Which knee?", page);
        Assert.DoesNotContain("Which side?", page);
        Assert.Equal(Pdf, await (await patient.GetAsync($"/case-form-files/{items[0].Id}")).Content.ReadAsByteArrayAsync());

        var send = $"{myUrl}?handler=Form&formId={form.Id}";
        async Task<HttpResponseMessage> Send(string knee, byte[]? file, bool consent) => await MultipartAsync(patient, send, myUrl,
            new() { [$"Answers[{items[1].Id}]"] = knee, ["consent"] = consent ? "true" : "false" }, $"Files[{items[2].Id}]", file, "xray.pdf");
        Assert.Equal(HttpStatusCode.OK, (await Send("Middle", Pdf, true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send("Left", null, true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send("Left", "not a pdf"u8.ToArray(), true)).StatusCode);
        // Only the scan uploaded before: nothing was kept from the refused attempts.
        Assert.Equal(1, await app.DbAsync(db => db.CaseReports.CountAsync()));
        Assert.Equal(HttpStatusCode.Redirect, (await Send("Left", Pdf, true)).StatusCode);

        var staffPage = await coordinator.HtmlAsync($"/Staff/Case/{code}");
        Assert.Contains("Which knee?", staffPage);
        Assert.Contains("File: xray.pdf", staffPage);
        Assert.Equal("xray.pdf", await app.DbAsync(async db => (await db.CaseReports.OrderByDescending(r => r.Id).FirstAsync()).FileName));

        var other = app.Browser();
        await other.PostAsync("/Account/PatientSignIn", new() { ["email"] = App.PatientEmail });
        await other.PostAsync("/Account/Code", new() { ["code"] = app.LatestCode(App.PatientEmail) });
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/case-form-files/{items[0].Id}")).StatusCode);
        Assert.Contains("/Account/Denied", (await other.GetAsync(url)).Headers.Location?.ToString());
    }

    [Fact]
    public async Task A_shortlisted_doctor_can_send_a_form_too()
    {
        using var app = new App();
        var treatment = await TreatmentAsync(app);
        var doctor = await ShortlistTests.DoctorAsync(app, "a@test.local", "Dr Alpha");
        var (code, patient, coordinator) = await ShortlistTests.CaseAsync(app);
        var url = $"/Staff/Forms?treatment={treatment}";
        await coordinator.PostAsync(url + "&handler=Save", new() { ["text"] = "Any allergies?", ["kind"] = "ShortText" }, url);
        await ShortlistTests.AddAsync(coordinator, code, doctor);

        var doctorA = app.Browser();
        await doctorA.SignInStaffAsync(app, "a@test.local");
        var docUrl = $"/Doctor/Case/{code}";
        await doctorA.PostAsync(docUrl + "?handler=SendForm", new() { ["treatmentId"] = $"{treatment}" }, docUrl);
        var mine = await patient.HtmlAsync($"/My/Case/{code}");
        Assert.Contains("Any allergies?", mine);
        // The patient does not learn which doctor asked.
        Assert.DoesNotContain("Dr Alpha", mine);
    }
}
