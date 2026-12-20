using System.Net;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedTour.Tests;

public class CallTests
{
    [Fact]
    public async Task A_patient_suggests_a_time_and_the_coordinator_books_and_closes_the_call()
    {
        using var app = new App();
        var doctor = await ShortlistTests.DoctorAsync(app, "a@test.local", "Dr Ada Alpha");
        var (code, patient, coordinator) = await ShortlistTests.CaseAsync(app);
        await ShortlistTests.AddAsync(coordinator, code, doctor);
        var doctorBrowser = app.Browser();
        await doctorBrowser.SignInStaffAsync(app, "a@test.local");
        var docUrl = $"/Doctor/Case/{code}";
        await doctorBrowser.PostAsync(docUrl + "?handler=Opinion", new() { ["opinion"] = "Yes", ["quote"] = "100", ["fee"] = "0" }, docUrl);
        foreach (var day in Enum.GetNames<DayOfWeek>())
            await doctorBrowser.PostAsync("/Doctor/Hours?handler=Add",
                new() { ["zone"] = "Asia/Kolkata", ["day"] = day, ["from"] = "16:00", ["to"] = "18:00" }, "/Doctor/Hours");
        await ShortlistTests.StaffAsync(coordinator, code, "Release", new() { ["recommendation"] = "Dr Alpha" });
        var entry = await app.DbAsync(async db => (await db.Shortlist.SingleAsync()).Id);
        var myUrl = $"/My/Case/{code}";
        await patient.PostAsync(myUrl + $"?handler=Choose&entryId={entry}", new(), myUrl);

        List<DateTimeOffset> slots;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            slots = await scope.ServiceProvider.GetRequiredService<CallService>().FreeSlotsAsync(await db.Doctors.SingleAsync());
        }
        // 16:00 in India is 10:30 UTC.
        Assert.Contains(slots, s => s.UtcDateTime.TimeOfDay == new TimeSpan(10, 30, 0));
        await patient.PostAsync(myUrl + "?handler=Times", new() { ["zone"] = "Africa/Lagos", ["times"] = slots[^1].ToString("o") }, myUrl);
        Assert.Contains("Africa/Lagos", await patient.HtmlAsync(myUrl));

        await ShortlistTests.StaffAsync(coordinator, code, "Book", new() { ["slot"] = slots[^1].ToString("o"), ["purpose"] = "FirstConsult" });
        var call = await app.DbAsync(db => db.Calls.SingleAsync());
        Assert.Equal(CaseState.ConsultScheduled, await ShortlistTests.StateAsync(app));
        Assert.Contains(app.Outbox.Messages, m => m.Subject.StartsWith("Video call booked") && m.Body.Contains("Africa/Lagos"));
        Assert.Contains(app.Outbox.Messages, m => m.To == "a@test.local" && m.Body.Contains("Asia/Kolkata"));
        // The same time cannot be booked twice.
        await ShortlistTests.StaffAsync(coordinator, code, "Book", new() { ["slot"] = slots[^1].ToString("o"), ["purpose"] = "FollowUp" });
        Assert.Equal(1, await app.DbAsync(db => db.Calls.CountAsync()));

        Assert.Equal(HttpStatusCode.OK, (await patient.GetAsync($"/Calls/Join/{call.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doctorBrowser.GetAsync($"/Calls/Join/{call.Id}")).StatusCode);
        var stranger = app.Browser();
        await stranger.PostAsync("/Account/PatientSignIn", new() { ["email"] = App.PatientEmail });
        await stranger.PostAsync("/Account/Code", new() { ["code"] = app.LatestCode(App.PatientEmail) });
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/Calls/Join/{call.Id}")).StatusCode);

        // A call weeks away is not open: no token, even for the patient.
        var page = $"/Calls/Join/{call.Id}";
        Assert.Equal(HttpStatusCode.NotFound, (await patient.PostAsync(page + "?handler=Token", new(), myUrl)).StatusCode);
        await app.DbAsync(async db =>
        {
            (await db.Calls.SingleAsync()).StartsAt = DateTimeOffset.UtcNow;
            return await db.SaveChangesAsync();
        });
        var token = await patient.PostAsync(page + "?handler=Token", new(), page);
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        Assert.Contains(call.RoomId.ToString(), await token.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync(page + "?handler=Token", new(), "/Enquiry")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await patient.PostAsync(page + "?handler=Notes", new() { ["notes"] = "x" }, page)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await coordinator.PostAsync(page + "?handler=Notes", new() { ["notes"] = "Seen" }, page)).StatusCode);

        await ShortlistTests.StaffAsync(coordinator, code, "FinishCall&callId=" + call.Id, new() { ["status"] = "Done", ["notes"] = "Private outcome" });
        Assert.Equal(CaseState.ConsultDone, await ShortlistTests.StateAsync(app));
        Assert.DoesNotContain("Private outcome", await patient.HtmlAsync(myUrl));
    }

    [Fact]
    public void Time_zones_use_current_names()
    {
        foreach (var zone in new[] { "Asia/Kolkata", "Africa/Lagos", "Europe/London", "America/New_York", "UTC" })
            Assert.Contains(zone, TimeZones.All);
        Assert.DoesNotContain("Asia/Calcutta", TimeZones.All);
    }

    [Fact]
    public void WhatsApp_links_need_a_country_code()
    {
        Assert.StartsWith("https://wa.me/919876543210?text=", CallService.WhatsAppLink("+91 98765 43210", "Hi"));
        Assert.Null(CallService.WhatsAppLink("98765 43210", "Hi"));
        Assert.Null(CallService.WhatsAppLink("", "Hi"));
    }
}
