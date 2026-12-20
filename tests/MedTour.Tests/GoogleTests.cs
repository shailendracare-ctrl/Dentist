using System.Net;
using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MedTour.Tests;

public class GoogleTests
{
    private static ClaimsPrincipal Google(string subject, string email, bool verified = true) => new(new ClaimsIdentity(
    [
        new(ClaimTypes.NameIdentifier, subject), new(ClaimTypes.Email, email), new("email_verified", verified ? "True" : "False"),
    ], "Google"));

    [Fact]
    public async Task Only_existing_staff_get_in_and_the_first_Google_account_stays_linked()
    {
        using var app = new App();
        using var scope = app.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<Accounts>();
        var google = scope.ServiceProvider.GetRequiredService<GoogleSignIn>();
        await accounts.CreateAsync("Coord", "coord@gmail.com", null, Roles.Coordinator, null);
        await accounts.CreateAsync("Pat", "pat@gmail.com", null, Roles.Patient, null);
        await accounts.CreateAsync("Other", "other@hospital.test", null, Roles.Coordinator, null);

        Assert.Null(await google.ResolveAsync(Google("1", "stranger@gmail.com")));
        Assert.Null(await google.ResolveAsync(Google("2", "pat@gmail.com")));
        Assert.Null(await google.ResolveAsync(Google("3", "coord@gmail.com", verified: false)));
        // Google is not the authority for this domain (no Workspace claim).
        Assert.Null(await google.ResolveAsync(Google("4", "other@hospital.test")));
        Assert.Equal("coord@gmail.com", (await google.ResolveAsync(Google("5", "coord@gmail.com")))?.Email);
        Assert.Null(await google.ResolveAsync(Google("6", "coord@gmail.com")));
        Assert.NotNull(await google.ResolveAsync(Google("5", "coord@gmail.com")));
    }

    [Fact]
    public async Task A_password_set_before_the_address_was_proven_is_removed()
    {
        using var app = new App();
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<Accounts>().CreateAsync("Doc", "doc@gmail.com", null, Roles.Doctor, App.Password);
        var user = await scope.ServiceProvider.GetRequiredService<GoogleSignIn>().ResolveAsync(Google("7", "doc@gmail.com"));
        Assert.False(await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().HasPasswordAsync(user!));
    }

    [Fact]
    public async Task The_button_appears_only_when_Google_is_set_up()
    {
        using var plain = new App();
        Assert.DoesNotContain("Sign in with Google", await plain.Browser().HtmlAsync("/Account/StaffSignIn"));

        using var app = new App();
        using var withGoogle = app.WithWebHostBuilder(b => b.UseSetting("Google:ClientId", "id").UseSetting("Google:ClientSecret", "secret"));
        var browser = new Browser(withGoogle.CreateClient(new() { AllowAutoRedirect = false }));
        Assert.Contains("Sign in with Google", await browser.HtmlAsync("/Account/StaffSignIn"));
        var challenge = await browser.PostAsync("/Account/ExternalLogin", new(), "/Account/StaffSignIn");
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        Assert.StartsWith("https://accounts.google.com/", challenge.Headers.Location!.ToString());
    }
}
