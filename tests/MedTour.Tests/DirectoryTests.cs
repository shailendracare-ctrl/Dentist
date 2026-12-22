using System.Net;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Tests;

public class DirectoryTests
{
    private const string Page = "/Admin/Directory";

    [Fact]
    public async Task An_admin_adds_edits_and_removes_clinics_and_agencies()
    {
        using var app = new App();
        var admin = app.Browser();
        await admin.SignInStaffAsync(app, App.AdminEmail);

        await admin.PostAsync(Page + "?handler=Clinic&id=0", new() { ["name"] = "North Clinic", ["city"] = "Pune", ["contactPerson"] = "Asha", ["phone"] = "123", ["email"] = "n@clinic.test" }, Page);
        var clinic = await app.DbAsync(db => db.Clinics.SingleAsync(c => c.Name == "North Clinic"));
        Assert.Equal(("Asha", "123", "n@clinic.test"), (clinic.ContactPerson, clinic.Phone, clinic.Email));

        await admin.PostAsync(Page + $"?handler=Clinic&id={clinic.Id}", new() { ["name"] = "South Clinic", ["city"] = "Goa", ["address"] = "1 Road" }, Page);
        clinic = await app.DbAsync(db => db.Clinics.SingleAsync(c => c.Id == clinic.Id));
        Assert.Equal(("South Clinic", "Goa", "1 Road"), (clinic.Name, clinic.City, clinic.Address));

        await admin.PostAsync(Page + "?handler=Partner&id=0&kind=TravelAgency", new() { ["name"] = "Go Travels", ["city"] = "Delhi", ["operatingCities"] = "Delhi, Jaipur" }, Page);
        var agency = await app.DbAsync(db => db.Partners.SingleAsync());
        Assert.Equal((PartnerKind.TravelAgency, "Delhi, Jaipur"), (agency.Kind, agency.OperatingCities));
        var html = await admin.HtmlAsync(Page);
        Assert.Contains("Operates in Delhi, Jaipur", html);
        Assert.Contains("data-confirm=\"Remove Go Travels?", html);

        // A missing name changes nothing.
        await admin.PostAsync(Page + $"?handler=Partner&id={agency.Id}", new() { ["city"] = "Agra" }, Page);
        Assert.Equal("Delhi", await app.DbAsync(async db => (await db.Partners.SingleAsync()).City));

        await admin.PostAsync(Page + $"?handler=RemovePartner&id={agency.Id}", new(), Page);
        await admin.PostAsync(Page + $"?handler=RemoveClinic&id={clinic.Id}", new(), Page);
        Assert.Equal(0, await app.DbAsync(db => db.Partners.CountAsync()));
        Assert.False(await app.DbAsync(db => db.Clinics.AnyAsync(c => c.Id == clinic.Id)));
    }

    [Fact]
    public async Task A_coordinator_cannot_remove_from_the_directory()
    {
        using var app = new App();
        var coordinator = app.Browser();
        await coordinator.SignInStaffAsync(app, App.CoordinatorEmail);
        var response = await coordinator.PostAsync(Page + "?handler=RemovePartner&id=1", new(), "/Staff/Forms");
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }
}
