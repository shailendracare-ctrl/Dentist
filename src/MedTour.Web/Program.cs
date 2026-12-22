using System.Security.Claims;
using System.Threading.RateLimiting;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddDbContext<AppDb>(o => o.UseSqlServer(config.GetConnectionString("Default")));
builder.Services.AddIdentity<AppUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 10;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDb>()
    .AddDefaultTokenProviders();
// Offered to staff only once a Google OAuth client is set (Google:ClientId and Google:ClientSecret).
if (config["Google:ClientId"] is { Length: > 0 } googleId && config["Google:ClientSecret"] is { Length: > 0 } googleSecret)
    builder.Services.AddAuthentication().AddOAuth(GoogleSignIn.Scheme, "Google", o => GoogleSignIn.Configure(o, googleId, googleSecret));
builder.Services.AddScoped<GoogleSignIn>();
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/StaffSignIn";
    o.AccessDeniedPath = "/Account/Denied";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    // Patient pages send an unsigned visitor to the patient sign-in, not the staff one.
    o.Events.OnRedirectToLogin = ctx =>
    {
        ctx.Response.Redirect(ctx.Request.Path.StartsWithSegments("/My") ? "/Account/PatientSignIn" : ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin))
    .AddPolicy("Reviewers", p => p.RequireRole(Roles.Admin, Roles.Coordinator))
    .AddPolicy(Roles.Doctor, p => p.RequireRole(Roles.Doctor))
    .AddPolicy(Roles.Patient, p => p.RequireRole(Roles.Patient));
builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Admin", Roles.Admin);
    o.Conventions.AuthorizeFolder("/Review", "Reviewers");
    o.Conventions.AuthorizeFolder("/Staff", "Reviewers");
    o.Conventions.AuthorizeFolder("/Doctor", Roles.Doctor);
    o.Conventions.AllowAnonymousToPage("/Doctor/Register");
    o.Conventions.AuthorizeFolder("/My", Roles.Patient);
});

// Limits password guessing, code requests, sign-ups and enquiries from one address.
var authPosts = config.GetValue("RateLimit:AuthPostsPerMinute", 20);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
        HttpMethods.IsPost(http.Request.Method)
        && (http.Request.Path.StartsWithSegments("/Account") || http.Request.Path.StartsWithSegments("/Doctor/Register") || http.Request.Path.StartsWithSegments("/Enquiry"))
            ? RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = authPosts, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter(""));
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<OutboxEmailSender>();
// Real email once Email:ConnectionString and Email:From are set (keep them in user secrets or App Service settings).
var emailKey = config["Email:ConnectionString"];
var emailFrom = config["Email:From"];
var realEmail = !string.IsNullOrWhiteSpace(emailKey) && !string.IsNullOrWhiteSpace(emailFrom);
builder.Services.AddSingleton<IEmailSender>(s =>
{
    var outbox = s.GetRequiredService<OutboxEmailSender>();
    if (!realEmail) return outbox;
    var azure = new AzureEmailSender(emailKey!, emailFrom!, s.GetRequiredService<ILogger<AzureEmailSender>>());
    return builder.Environment.IsDevelopment() ? new DemoAwareEmailSender(outbox, azure) : azure;
});
// Video uses the same Communication Services resource as email, unless a separate key is given.
var commsKey = config["Communication:ConnectionString"] is { Length: > 0 } own ? own : emailKey;
if (!string.IsNullOrWhiteSpace(commsKey)) builder.Services.AddSingleton<ICommsTokens>(new AzureCommsTokens(commsKey));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<DocumentStore>();
builder.Services.AddScoped<FormService>();
builder.Services.AddScoped<BusinessSettings>();
builder.Services.AddScoped<SignInCodes>();
builder.Services.AddScoped<PendingSignIn>();
builder.Services.AddScoped<AuditLog>();
builder.Services.AddScoped<SiteContent>();
builder.Services.AddScoped<Accounts>();
builder.Services.AddScoped<DoctorService>();
builder.Services.AddScoped<CaseService>();
builder.Services.AddScoped<ShortlistService>();
builder.Services.AddScoped<CallService>();
builder.Services.AddHostedService<CallReminders>();

var app = builder.Build();

// Without real email, running outside development would silently send no sign-in codes.
if (!realEmail && !app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
    throw new InvalidOperationException("Set Email:ConnectionString and Email:From before running outside Development.");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    if (db.Database.IsSqlServer()) await db.Database.MigrateAsync();
    else await db.Database.EnsureCreatedAsync();
    await Seed.RunAsync(scope.ServiceProvider, app.Configuration);
}

app.Use(async (http, next) =>
{
    var h = http.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    // The one inline style allowed is "display:none", which ASP.NET's validation summary writes.
    // The video room alone talks to Microsoft's calling service and styles its video elements.
    h.ContentSecurityPolicy = http.Request.Path.StartsWithSegments("/Calls")
        ? "default-src 'self'; connect-src 'self' https://*.skype.com wss://*.skype.com https://*.microsoft.com wss://*.microsoft.com " +
          "https://*.azure.com wss://*.azure.com https://*.azure.net https://*.office.com wss://*.office.com; " +
          "style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; worker-src 'self' blob:; frame-ancestors 'none'"
        : "default-src 'self'; style-src 'self' 'unsafe-hashes' 'sha256-aqNNdDLnnrDOnTNdkJpYlAxKVJtLt9CtFLklmInuUAE='; frame-ancestors 'none'";
    h["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();

// Pictures and the video on the public site. A doctor's photo is served only while they are approved.
app.MapGet("/media/doctor/{id:int}", async (int id, AppDb db, DocumentStore store) =>
{
    var photo = await db.Documents
        .Where(d => d.DoctorProfileId == id && d.Kind == DocumentKind.Photo && d.ContentType.StartsWith("image/")
            && d.Doctor.Status == DoctorStatus.Approved && !d.Doctor.User.Disabled)
        .OrderByDescending(d => d.Id).FirstOrDefaultAsync();
    return photo is null ? Results.NotFound() : Results.File(store.Open(photo.StoredName), photo.ContentType);
});
app.MapGet("/media/clinic/{id:int}", async (int id, AppDb db, DocumentStore store) =>
    await db.Clinics.FindAsync(id) is { PhotoStoredName: { } name, PhotoContentType: { } type }
        ? Results.File(store.Open(name), type) : Results.NotFound());
app.MapGet("/media/partner/{id:int}", async (int id, AppDb db, DocumentStore store) =>
    await db.Partners.FindAsync(id) is { PhotoStoredName: { } name, PhotoContentType: { } type }
        ? Results.File(store.Open(name), type) : Results.NotFound()).RequireAuthorization(p => p.RequireRole(Roles.Admin));
app.MapGet("/media/treatment/{id:int}", async (int id, AppDb db, DocumentStore store) =>
    await db.Treatments.FindAsync(id) is { PhotoStoredName: { } name, PhotoContentType: { } type }
        ? Results.File(store.Open(name), type) : Results.NotFound());
app.MapGet("/media/testimonial/{id:int}", async (int id, ClaimsPrincipal user, AppDb db, DocumentStore store) =>
    await db.Testimonials.FindAsync(id) is { PhotoStoredName: { } name, PhotoContentType: { } type } t
        && (t.Published || user.IsInRole(Roles.Admin))
        ? Results.File(store.Open(name), type) : Results.NotFound());
app.MapGet("/media/video", async (SiteContent site, DocumentStore store) =>
    await site.VideoAsync() is var (name, type)
        ? Results.File(store.Open(name), type, enableRangeProcessing: true) : Results.NotFound());

// A doctor's documents: only that doctor and the reviewers may open them.
app.MapGet("/documents/{id:int}", async (int id, ClaimsPrincipal user, AppDb db, DocumentStore store) =>
{
    var doc = await db.Documents.Include(d => d.Doctor).SingleOrDefaultAsync(d => d.Id == id);
    var mayOpen = doc is not null && (user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Coordinator)
        || doc.Doctor.UserId == user.FindFirstValue(ClaimTypes.NameIdentifier));
    return mayOpen ? Results.File(store.Open(doc!.StoredName), doc.ContentType, doc.FileName) : Results.NotFound();
}).RequireAuthorization();

// A patient's report: that patient, the coordinating staff and a shortlisted doctor may open it. Staff and doctor views are logged.
// Information files: in the editor for staff, and on a sent form for staff and that patient.
app.MapGet("/form-files/{id:int}", async (int id, ClaimsPrincipal user, AppDb db, DocumentStore store) =>
{
    var item = await db.FormQuestions.FindAsync(id);
    if (!(user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Coordinator)) || item is null || item.StoredName == "") return Results.NotFound();
    return Results.File(store.Open(item.StoredName), item.ContentType, item.FileName);
}).RequireAuthorization();
app.MapGet("/case-form-files/{id:int}", async (int id, ClaimsPrincipal user, AppDb db, DocumentStore store) =>
{
    var item = await db.CaseFormItems.Include(i => i.CaseForm).SingleOrDefaultAsync(i => i.Id == id);
    if (item is null || item.StoredName == "") return Results.NotFound();
    var me = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!(user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Coordinator))
        && !await db.Cases.AnyAsync(c => c.Id == item.CaseForm.PatientCaseId && c.PatientUserId == me)) return Results.NotFound();
    return Results.File(store.Open(item.StoredName), item.ContentType, item.FileName);
}).RequireAuthorization();

app.MapGet("/reports/{id:int}", async (int id, ClaimsPrincipal user, AppDb db, DocumentStore store, AuditLog audit) =>
{
    var report = await db.CaseReports.Include(r => r.Case).SingleOrDefaultAsync(r => r.Id == id);
    if (report is null) return Results.NotFound();
    var staff = user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Coordinator);
    var me = user.FindFirstValue(ClaimTypes.NameIdentifier);
    var doctor = false;
    if (user.IsInRole(Roles.Doctor))
    {
        var entry = await db.Shortlist.Include(e => e.Case).Include(e => e.Doctor).ThenInclude(d => d.User)
            .SingleOrDefaultAsync(e => e.PatientCaseId == report.PatientCaseId && e.Doctor.UserId == me);
        doctor = entry is not null && ShortlistService.MayView(entry.Case, entry);
    }
    if (!staff && !doctor && !(user.IsInRole(Roles.Patient) && report.Case.PatientUserId == me))
        return Results.NotFound();
    if (staff || doctor) await audit.AddAsync(user.Identity?.Name ?? "", $"{report.Case.Code}: opened report {report.Id}");
    return Results.File(store.Open(report.StoredName), report.ContentType, report.FileName);
}).RequireAuthorization();

app.Run();

public partial class Program;
