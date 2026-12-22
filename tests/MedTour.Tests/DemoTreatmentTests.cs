using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MedTour.Tests;

public class DemoTreatmentTests
{
    [Fact]
    public async Task A_sample_treatment_shows_only_when_asked_for()
    {
        using var app = new App();
        Assert.DoesNotContain("Dental implants", await app.Browser().HtmlAsync("/"));
        using var other = new App();
        using var seeded = other.WithWebHostBuilder(b => b.UseSetting("Seed:DemoTreatment", "true"));
        var html = await seeded.CreateClient().GetStringAsync("/");
        Assert.Contains("Dental implants", html);
    }
}
