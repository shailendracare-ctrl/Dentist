using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Tests;

public class TreatmentTickTests
{
    [Fact]
    public async Task A_treatment_filters_doctors_only_after_a_reviewer_confirms_it()
    {
        using var app = new App();
        var alpha = await ShortlistTests.DoctorAsync(app, "a@test.local", "Dr Alpha");
        await ShortlistTests.DoctorAsync(app, "b@test.local", "Dr Beta");
        var (specialty, treatment) = await app.DbAsync(async db =>
        {
            var s = (await db.Doctors.FirstAsync()).Specialty;
            var t = db.Treatments.Add(new Treatment { Name = "Implants", Specialty = s, Description = "D" }).Entity;
            await db.SaveChangesAsync();
            return (s, t.Id);
        });

        var doctor = app.Browser();
        await doctor.SignInStaffAsync(app, "a@test.local");
        await doctor.PostAsync("/Doctor/Profile?handler=Treatments", new() { ["treatments"] = $"{treatment}" }, "/Doctor/Profile");
        // Claimed only: nothing shows yet, and the card still leads to the specialty.
        var home = await app.Browser().HtmlAsync("/");
        Assert.DoesNotContain("Performs:", home);
        Assert.DoesNotContain("See doctors for this treatment", home);

        var coordinator = app.Browser();
        await coordinator.SignInStaffAsync(app, App.CoordinatorEmail);
        Assert.Contains("Treatments to confirm", await coordinator.HtmlAsync("/Review"));
        var review = $"/Review/Doctor/{alpha}";
        await coordinator.PostAsync(review + "?handler=Treatments", new() { ["treatments"] = $"{treatment}" }, review);

        var filtered = await app.Browser().HtmlAsync($"/?treatment={treatment}");
        Assert.Contains("Dr Alpha", filtered);
        Assert.DoesNotContain("Dr Beta", filtered);
        Assert.Contains("Performs: Implants", filtered);
        Assert.Contains("Dr Beta", await app.Browser().HtmlAsync("/"));

        // Saving the same ticks again keeps the confirmation; unticking removes the treatment.
        await doctor.PostAsync("/Doctor/Profile?handler=Treatments", new() { ["treatments"] = $"{treatment}" }, "/Doctor/Profile");
        Assert.True(await app.DbAsync(async db => (await db.Set<DoctorTreatment>().SingleAsync()).Confirmed));
        await doctor.PostAsync("/Doctor/Profile?handler=Treatments", new(), "/Doctor/Profile");
        Assert.Equal(0, await app.DbAsync(db => db.Set<DoctorTreatment>().CountAsync()));
    }
}
