using System.Net;
using System.Text.RegularExpressions;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MedTour.Tests;

/// <summary>The real app over an in-memory SQLite database and a temporary upload folder.</summary>
public sealed class App : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@test.local", CoordinatorEmail = "coord@test.local", PatientEmail = "patient@test.local";
    public const string Password = "Test-Password-1";
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly string _uploads = Directory.CreateTempSubdirectory("medtour-tests").FullName;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        builder.UseEnvironment("Testing");
        builder.UseSetting("Storage:Path", _uploads);
        builder.UseSetting("RateLimit:AuthPostsPerMinute", "1000");
        var seed = new[] { ("Admin", AdminEmail), ("Coordinator", CoordinatorEmail), ("Patient", PatientEmail) };
        for (var i = 0; i < seed.Length; i++)
        {
            builder.UseSetting($"Seed:Users:{i}:Name", "Test " + seed[i].Item1);
            builder.UseSetting($"Seed:Users:{i}:Email", seed[i].Item2);
            builder.UseSetting($"Seed:Users:{i}:Role", seed[i].Item1);
            if (seed[i].Item1 != "Patient") builder.UseSetting($"Seed:Users:{i}:Password", Password);
        }
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDb>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDb>>();
            services.AddDbContext<AppDb>(o => o.UseSqlite(_connection));
            // Never the real calling service from a test.
            services.RemoveAll<ICommsTokens>();
            services.AddSingleton<ICommsTokens, FakeTokens>();
        });
    }

    public Browser Browser() => new(CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }));

    public OutboxEmailSender Outbox => Services.GetRequiredService<OutboxEmailSender>();

    public string LatestCode(string email) =>
        Regex.Match(Outbox.Messages.Last(m => m.To == email && m.Body.Contains("Your code")).Body, @"\d{6}").Value;

    public async Task<T> DbAsync<T>(Func<AppDb, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDb>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _connection.Dispose();
        if (Directory.Exists(_uploads)) Directory.Delete(_uploads, recursive: true);
    }
}

/// <summary>Cookies and anti-forgery tokens, as a browser would handle them.</summary>
public sealed class Browser(HttpClient http)
{
    public HttpClient Http => http;

    public Task<HttpResponseMessage> GetAsync(string url) => http.GetAsync(url);

    public async Task<string> HtmlAsync(string url)
    {
        var response = await http.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private async Task<string> TokenAsync(string formPage) =>
        Regex.Match(await (await http.GetAsync(formPage)).Content.ReadAsStringAsync(),
            "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;

    public async Task<HttpResponseMessage> PostAsync(string url, Dictionary<string, string> fields, string? formPage = null)
    {
        fields["__RequestVerificationToken"] = await TokenAsync(formPage ?? url);
        return await http.PostAsync(url, new FormUrlEncodedContent(fields));
    }

    public async Task<HttpResponseMessage> UploadAsync(string url, string kind, string fileName, byte[] bytes, string formPage, string field = "file")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(await TokenAsync(formPage)), "__RequestVerificationToken" },
            { new StringContent(kind), "kind" },
            { new ByteArrayContent(bytes), field, fileName },
        };
        return await http.PostAsync(url, form);
    }

    public async Task SignInStaffAsync(App app, string email, string password = App.Password)
    {
        var first = await PostAsync("/Account/StaffSignIn", new() { ["email"] = email, ["password"] = password });
        Assert.Equal("/Account/Code", first.Headers.Location?.ToString());
        var second = await PostAsync("/Account/Code", new() { ["code"] = app.LatestCode(email) });
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
    }
}

public sealed class FakeTokens : ICommsTokens
{
    public Task<CommsAccess> IssueAsync(string? userId) => Task.FromResult(new CommsAccess(userId ?? "fake-user", "fake-token"));
}
