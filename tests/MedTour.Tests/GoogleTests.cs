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
    public async Task A_Gmail_staff_member_gets_no_password_link_once_Google_is_set_up()
    {
        using var app = new App();
        using var withGoogle = app.WithWebHostBuilder(b => b.UseSetting("Google:ClientId", "id").UseSetting("Google:ClientSecret", "secret"));
        var admin = new Browser(withGoogle.CreateClient(new() { AllowAutoRedirect = false }));
        var outbox = withGoogle.Services.GetRequiredService<OutboxEmailSender>();
        await admin.PostAsync("/Account/StaffSignIn", new() { ["email"] = App.AdminEmail, ["password"] = App.Password });
        var code = System.Text.RegularExpressions.Regex.Match(outbox.Messages.Last(m => m.Body.Contains("Your code")).Body, @"\d{6}").Value;
        await admin.PostAsync("/Account/Code", new() { ["code"] = code });

        foreach (var (name, email) in new[] { ("Gee", "gee@gmail.com"), ("Other", "other@clinic.test") })
            await admin.PostAsync("/Admin/Users?handler=Add", new() { ["name"] = name, ["email"] = email, ["role"] = Roles.Coordinator }, "/Admin/Users");
        var invite = Assert.Single(outbox.Messages, m => m.To == "gee@gmail.com");
        Assert.Contains("Sign in with Google", invite.Body);
        Assert.DoesNotContain("SetPassword", invite.Body);
        Assert.Contains("SetPassword", Assert.Single(outbox.Messages, m => m.To == "other@clinic.test").Body);

        using var scope = withGoogle.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var gmail = (await users.FindByEmailAsync("gee@gmail.com"))!;
        var page = await admin.HtmlAsync("/Admin/Users");
        Assert.DoesNotContain($"handler=Reset&id={gmail.Id}", page);
        Assert.DoesNotContain($"/Admin/Users/{gmail.Id}?handler=Reset", page);
        Assert.Contains("Send password link", page);
        Assert.Contains($"data-confirm=\"Disable Gee (gee@gmail.com)?", page);
        Assert.Contains("/confirm.js", page);
        var refused = await admin.PostAsync($"/Admin/Users?handler=Reset&id={gmail.Id}", new(), "/Admin/Users");
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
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
