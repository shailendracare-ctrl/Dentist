using System.Security.Cryptography;
using MedTour.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Services;

/// <summary>Everything that changes an application goes through here.</summary>
public class CaseService(AppDb db, UserManager<AppUser> users, Accounts accounts, DocumentStore store, BusinessSettings settings,
    IEmailSender email, AuditLog audit, TimeProvider time)
{
    public const int MaxMessageLength = 4000;
    private const string ReportsRequested = "Reports requested";
    // No 0/O or 1/I/L, so an ID read out on the phone is not mistaken.
    private const string CodeLetters = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <summary>
    /// Creates the application, and the patient's account if there is none. <paramref name="signedIn"/> is the
    /// signed-in patient, if any. The result is the same whether or not the email was already known.
    /// </summary>
    public async Task<PatientCase> SubmitAsync(PatientCase c, AppUser? signedIn, string baseUrl)
    {
        var now = time.GetUtcNow();
        if (signedIn is not null) c.Email = signedIn.Email!;
        c.Email = c.Email.Trim();
        var user = signedIn ?? await users.FindByEmailAsync(c.Email);
        if (user is not null)
        {
            // Filtered in memory: SQLite (used by the tests) cannot compare DateTimeOffset.
            var recent = await db.Cases.Where(x => x.PatientUserId == user.Id).Select(x => x.CreatedAt).ToListAsync();
            if (recent.Count(at => at > now.AddDays(-1)) >= await settings.GetAsync(BusinessSettings.EnquiriesPerDay))
                throw new RuleException("We already have several enquiries from this email today. Sign in to add to one of them.");
        }

        // All or nothing: no account without its application.
        await using var tx = await db.Database.BeginTransactionAsync();
        user ??= await accounts.CreateAsync(c.Name, c.Email, null, Roles.Patient, null);
        c.PatientUserId = user.Id;
        c.State = CaseState.NewEnquiry;
        c.CreatedAt = c.ContactConsentAt = now;
        do c.Code = $"MT-{now:yy}-{RandomNumberGenerator.GetString(CodeLetters, 6)}";
        while (await db.Cases.AnyAsync(x => x.Code == c.Code));
        c.Events.Add(new CaseEvent { State = c.State, ByName = c.Name, Note = "Enquiry submitted", At = now });
        db.Cases.Add(c);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        await email.SendAsync(user.Email!, $"Your MedTour application {c.Code}",
            $"We received your enquiry. Your application ID is {c.Code}. See its progress here: {baseUrl}/My/Case/{c.Code}");
        return c;
    }

    public IQueryable<PatientCase> WithDetails() =>
        db.Cases.Include(c => c.Patient).Include(c => c.PreferredDoctor!).ThenInclude(d => d.User)
            .Include(c => c.Shortlist).ThenInclude(e => e.Doctor).ThenInclude(d => d.User)
            .Include(c => c.Shortlist).ThenInclude(e => e.Doctor).ThenInclude(d => d.Clinics)
            .Include(c => c.Shortlist).ThenInclude(e => e.Messages)
            .Include(c => c.Calls).Include(c => c.Forms).ThenInclude(f => f.Items)
            .Include(c => c.Messages).Include(c => c.Reports).Include(c => c.Events).AsSplitQuery();

    /// <summary>A message or, for staff only, an internal note.</summary>
    public async Task AddMessageAsync(PatientCase c, string? body, bool fromPatient, bool note, string byName, string baseUrl)
    {
        body = body?.Trim() ?? "";
        if (body.Length == 0) throw new RuleException("Write a message first.");
        if (body.Length > MaxMessageLength) throw new RuleException($"Keep a message under {MaxMessageLength} characters.");
        note = note && !fromPatient;
        c.Messages.Add(new CaseMessage { FromPatient = fromPatient, Internal = note, ByName = byName, Body = body, At = time.GetUtcNow() });
        await db.SaveChangesAsync();
        // The alert carries only the ID and a link, never what was written.
        if (!fromPatient && !note)
            await email.SendAsync(c.Patient.Email!, $"New message on application {c.Code}",
                $"You have a new message. Read it here: {baseUrl}/My/Case/{c.Code}");
    }

    /// <summary>Marks what the other side wrote as read.</summary>
    public async Task MarkReadAsync(PatientCase c, bool byPatient)
    {
        var unread = c.Messages.Where(m => m.ReadAt is null && !m.Internal && m.FromPatient != byPatient).ToList();
        if (unread.Count == 0) return;
        foreach (var m in unread) m.ReadAt = time.GetUtcNow();
        await db.SaveChangesAsync();
    }

    public async Task UploadReportAsync(PatientCase c, IFormFile? file, bool consent, string byName)
    {
        if (c.State == CaseState.Closed) throw new RuleException("This application is closed.");
        if (file is null) throw new RuleException("Choose a file.");
        if (c.ReportConsentAt is null && !consent)
            throw new RuleException("Consent to sharing medical reports is needed before uploading.");
        if (c.Reports.Count >= await settings.GetAsync(BusinessSettings.MaxReportsPerCase))
            throw new RuleException("This application has the largest number of files already. Send a message instead.");
        await using var content = file.OpenReadStream();
        var maxBytes = await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024;
        var (stored, contentType) = await store.SaveAsync(content, file.Length, maxBytes);
        c.ReportConsentAt ??= time.GetUtcNow();
        c.Reports.Add(new CaseReport
        {
            FileName = Path.GetFileName(file.FileName), StoredName = stored, ContentType = contentType, ByName = byName, UploadedAt = time.GetUtcNow(),
        });
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: report uploaded");
    }

    public async Task RequestReportsAsync(PatientCase c, string byName, string baseUrl)
    {
        if (c.State is not (CaseState.NewEnquiry or CaseState.DoctorReview))
            throw new RuleException("Reports can be requested from a new enquiry or during doctor review.");
        await ChangeAsync(c, CaseState.AwaitingReports, ReportsRequested, byName);
        await AddMessageAsync(c, "Please upload your medical reports on this page.", fromPatient: false, note: false, byName, baseUrl);
    }

    public async Task CloseAsync(PatientCase c, string? reason, string byName)
    {
        if (c.State == CaseState.Closed) throw new RuleException("This application is already closed.");
        if (string.IsNullOrWhiteSpace(reason)) throw new RuleException("Give a reason for closing.");
        await ChangeAsync(c, CaseState.Closed, reason.Trim(), byName);
    }

    /// <summary>Returns to the state the application was in before it was closed. The ID stays the same.</summary>
    public async Task ReopenAsync(PatientCase c, string byName)
    {
        if (c.State != CaseState.Closed) throw new RuleException("Only a closed application can be reopened.");
        var before = c.Events.Where(e => e.State != CaseState.Closed).OrderByDescending(e => e.Id).First().State;
        await ChangeAsync(c, before, "Reopened", byName);
    }

    private async Task ChangeAsync(PatientCase c, CaseState state, string note, string byName)
    {
        c.State = state;
        c.Events.Add(new CaseEvent { State = state, ByName = byName, Note = note, At = time.GetUtcNow() });
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: {Label(state)}");
    }

    public static string Label(CaseState s) => s switch
    {
        CaseState.NewEnquiry => "New enquiry",
        CaseState.AwaitingReports => "Awaiting reports",
        CaseState.DoctorReview => "Doctor review",
        CaseState.OptionsPresented => "Options presented",
        CaseState.AwaitingConsultFee => "Awaiting consult fee",
        CaseState.DoctorChosen => "Doctor chosen",
        CaseState.ConsultScheduled => "Video call booked",
        CaseState.ConsultDone => "Video call done",
        _ => "Closed",
    };

    /// <summary>Files have arrived (since the last request for them) and nothing further has happened yet.</summary>
    public static bool ReportsReceived(PatientCase c)
    {
        if (c.State is not (CaseState.NewEnquiry or CaseState.AwaitingReports)) return false;
        var asked = c.Events.LastOrDefault(e => e.Note == ReportsRequested)?.At;
        return c.Reports.Any(r => asked is null || r.UploadedAt >= asked);
    }

    /// <summary>The status to show for an application.</summary>
    public static string Status(PatientCase c) => ReportsReceived(c) ? "Reports received" : Label(c.State);

    /// <summary>Since when the patient has been waiting for an answer, or null if nobody is waiting.</summary>
    public static DateTimeOffset? WaitingSince(PatientCase c)
    {
        if (c.State == CaseState.Closed) return null;
        var spoken = c.Messages.Where(m => !m.Internal).OrderBy(m => m.Id).ToList();
        var answered = spoken.FindLastIndex(m => !m.FromPatient);
        if (answered < 0) return c.CreatedAt;
        DateTimeOffset? message = answered + 1 < spoken.Count ? spoken[answered + 1].At : null;
        var upload = c.Reports.Where(r => r.UploadedAt > spoken[answered].At).Min(r => (DateTimeOffset?)r.UploadedAt);
        return upload is null || message < upload ? message : upload;
    }
}
