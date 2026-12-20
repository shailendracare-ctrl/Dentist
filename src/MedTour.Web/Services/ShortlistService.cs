using System.Globalization;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Services;

/// <summary>The shortlist: who is asked, what they answer, what the patient sees and chooses.</summary>
public class ShortlistService(AppDb db, BusinessSettings settings, IEmailSender email, AuditLog audit, TimeProvider time)
{
    // A guard against typing mistakes, not a business limit.
    private const long MaxQuoteUsdMinor = 100_000_000;

    /// <summary>The doctors a patient can choose between.</summary>
    public static IEnumerable<ShortlistEntry> Options(PatientCase c) =>
        c.Shortlist.Where(e => !e.Withdrawn && !e.Declined && e.RespondedAt is not null).OrderBy(e => e.Id);

    public static ShortlistEntry? Chosen(PatientCase c) => c.Shortlist.FirstOrDefault(e => e.Id == c.ChosenEntryId);

    /// <summary>A doctor works on a case while shortlisted, and only the chosen doctor once the patient has chosen.</summary>
    public static bool MayView(PatientCase c, ShortlistEntry e) =>
        c.State != CaseState.Closed && !e.Withdrawn && e.Doctor.Status == DoctorStatus.Approved && !e.Doctor.User.Disabled
        && (c.ChosenEntryId is null || c.ChosenEntryId == e.Id);

    public async Task RecordShareConsentAsync(PatientCase c, string byName)
    {
        if (c.State == CaseState.Closed) throw new RuleException("This application is closed.");
        if (c.ShareConsentAt is not null) return;
        c.ShareConsentAt = time.GetUtcNow();
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: consent to share with doctors recorded");
    }

    public async Task AddAsync(PatientCase c, int doctorId, string? reason, string? interest, string? summary, string byName, string baseUrl)
    {
        if (c.State is not (CaseState.NewEnquiry or CaseState.AwaitingReports or CaseState.DoctorReview))
            throw new RuleException("Doctors cannot be added at this stage.");
        if (c.ShareConsentAt is null) throw new RuleException("The patient has not agreed to share their case with doctors.");
        if (c.Reports.Count == 0) throw new RuleException("Upload the medical reports first.");
        if (string.IsNullOrWhiteSpace(summary)) throw new RuleException("Write the case summary the doctor will read.");
        if (string.IsNullOrWhiteSpace(reason)) throw new RuleException("Give the reason for choosing this doctor.");
        var doctor = await db.Doctors.Include(d => d.User)
            .SingleOrDefaultAsync(d => d.Id == doctorId && d.Status == DoctorStatus.Approved && !d.User.Disabled)
            ?? throw new RuleException("Choose an approved doctor.");

        var entry = c.Shortlist.FirstOrDefault(e => e.DoctorProfileId == doctorId);
        if (entry is { Withdrawn: false }) throw new RuleException("That doctor is already on the shortlist.");
        var max = await settings.GetAsync(BusinessSettings.ShortlistSize);
        if (c.Shortlist.Count(e => !e.Withdrawn) >= max) throw new RuleException($"A shortlist holds at most {max} doctors.");
        if (entry is null) c.Shortlist.Add(entry = new ShortlistEntry { DoctorProfileId = doctorId, Doctor = doctor });
        entry.Withdrawn = false;
        entry.Reason = reason.Trim();
        entry.Interest = interest?.Trim() ?? "";
        c.Summary = summary.Trim();
        if (c.State == CaseState.DoctorReview) await db.SaveChangesAsync();
        else await MoveAsync(c, CaseState.DoctorReview, "Doctors shortlisted", byName);
        await audit.AddAsync(byName, $"{c.Code}: shared with {doctor.User.Email}");
        await email.SendAsync(doctor.User.Email!, $"A case for your opinion: {c.Code}",
            $"You are asked for an opinion on application {c.Code}. Sign in to read it: {baseUrl}/Doctor/Case/{c.Code}");
    }

    public async Task WithdrawAsync(PatientCase c, int entryId, string byName)
    {
        if (c.State != CaseState.DoctorReview) throw new RuleException("Doctors can be removed during doctor review only.");
        var entry = Find(c, entryId);
        entry.Withdrawn = true;
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: doctor removed from the shortlist");
    }

    /// <summary>The doctor's answer. It can be changed until the coordinator shows the options to the patient.</summary>
    public async Task RespondAsync(PatientCase c, ShortlistEntry e, bool decline, string? opinion, string? quote, string? fee)
    {
        if (!MayView(c, e) || c.State != CaseState.DoctorReview) throw new RuleException("This case is not open for opinions.");
        opinion = opinion?.Trim() ?? "";
        if (opinion.Length == 0) throw new RuleException(decline ? "Say why you are declining." : "Write your opinion.");
        if (opinion.Length > CaseService.MaxMessageLength) throw new RuleException($"Keep it under {CaseService.MaxMessageLength} characters.");
        long quoteMinor = 0, feeMinor = 0;
        if (!decline)
        {
            quoteMinor = UsdMinor(quote, "the treatment quote");
            feeMinor = UsdMinor(fee, "the video call fee (0 if free)");
            if (quoteMinor is <= 0 or > MaxQuoteUsdMinor) throw new RuleException("Check the treatment quote.");
            var maxFee = await settings.GetAsync(BusinessSettings.MaxConsultFeeUsdMinor);
            if (feeMinor > maxFee) throw new RuleException($"The video call fee can be at most {Usd(maxFee)}.");
        }
        (e.Declined, e.Opinion, e.QuoteUsdMinor, e.ConsultFeeUsdMinor, e.RespondedAt) = (decline, opinion, quoteMinor, feeMinor, time.GetUtcNow());
        await db.SaveChangesAsync();
    }

    public async Task ReleaseAsync(PatientCase c, string? recommendation, string byName, string baseUrl)
    {
        if (c.State != CaseState.DoctorReview) throw new RuleException("Options can be released during doctor review only.");
        if (!Options(c).Any()) throw new RuleException("No doctor has given an opinion yet.");
        if (string.IsNullOrWhiteSpace(recommendation)) throw new RuleException("Write your recommendation and reasons.");
        c.Recommendation = recommendation.Trim();
        await MoveAsync(c, CaseState.OptionsPresented, "Options shown to the patient", byName);
        await email.SendAsync(c.Patient.Email!, $"Your options are ready: {c.Code}", $"See them here: {baseUrl}/My/Case/{c.Code}");
    }

    public async Task ChooseAsync(PatientCase c, int entryId, string byName)
    {
        if (c.State != CaseState.OptionsPresented) throw new RuleException("There is nothing to choose at this stage.");
        var entry = Options(c).FirstOrDefault(e => e.Id == entryId) ?? throw new RuleException("Choose one of the doctors listed.");
        c.ChosenEntryId = entry.Id;
        await MoveAsync(c, entry.ConsultFeeUsdMinor > 0 ? CaseState.AwaitingConsultFee : CaseState.DoctorChosen,
            $"Chose {entry.Doctor.User.FullName}", byName);
    }

    /// <summary>Until a payment provider is connected, the coordinator confirms the money arrived.</summary>
    public async Task ConfirmFeeAsync(PatientCase c, string? reference, string byName)
    {
        if (c.State != CaseState.AwaitingConsultFee) throw new RuleException("No consult fee is awaited.");
        if (string.IsNullOrWhiteSpace(reference)) throw new RuleException("Give the payment reference.");
        c.FeePaidAt = time.GetUtcNow();
        var fee = Usd(Chosen(c)!.ConsultFeeUsdMinor);
        await MoveAsync(c, CaseState.DoctorChosen, $"Fee {fee} received, reference {reference.Trim()}", byName);
    }

    /// <summary>Back a step: to change the shortlist, or because a choice can no longer go ahead.</summary>
    public async Task GoBackAsync(PatientCase c, string? reason, string byName)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new RuleException("Give a reason.");
        var to = c.State switch
        {
            CaseState.OptionsPresented => CaseState.DoctorReview,
            CaseState.AwaitingConsultFee or CaseState.DoctorChosen or CaseState.ConsultScheduled => CaseState.OptionsPresented,
            _ => throw new RuleException("There is no step to go back to."),
        };
        var note = reason.Trim() + (c.FeePaidAt is null ? "" : " (consult fee was paid: refund it)");
        c.ChosenEntryId = null;
        foreach (var call in c.Calls.Where(x => x.Status == CallStatus.Scheduled)) call.Status = CallStatus.Cancelled;
        c.FeePaidAt = null;
        await MoveAsync(c, to, note, byName);
    }

    public async Task MessageAsync(PatientCase c, ShortlistEntry e, string? body, bool fromDoctor, string byName, string baseUrl)
    {
        body = body?.Trim() ?? "";
        if (body.Length == 0) throw new RuleException("Write a message first.");
        if (body.Length > CaseService.MaxMessageLength) throw new RuleException($"Keep a message under {CaseService.MaxMessageLength} characters.");
        if (fromDoctor && !MayView(c, e)) throw new RuleException("This case is no longer open to you.");
        e.Messages.Add(new DoctorMessage { FromDoctor = fromDoctor, ByName = byName, Body = body, At = time.GetUtcNow() });
        await db.SaveChangesAsync();
        if (!fromDoctor)
            await email.SendAsync(e.Doctor.User.Email!, $"New message on application {c.Code}",
                $"You have a new message. Read it here: {baseUrl}/Doctor/Case/{c.Code}");
    }

    public async Task MarkReadAsync(ShortlistEntry e, bool byDoctor)
    {
        var unread = e.Messages.Where(m => m.ReadAt is null && m.FromDoctor != byDoctor).ToList();
        if (unread.Count == 0) return;
        foreach (var m in unread) m.ReadAt = time.GetUtcNow();
        await db.SaveChangesAsync();
    }

    public static string Usd(long minor) => "US$" + (minor / 100m).ToString("#,##0.##", CultureInfo.InvariantCulture);

    private static long UsdMinor(string? text, string what)
    {
        if (!decimal.TryParse(text?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value > 10_000_000m || decimal.Round(value, 2) != value)
            throw new RuleException($"Enter {what} in US dollars, such as 4500 or 49.50.");
        return (long)(value * 100);
    }

    private static ShortlistEntry Find(PatientCase c, int entryId) =>
        c.Shortlist.FirstOrDefault(e => e.Id == entryId && !e.Withdrawn) ?? throw new RuleException("That doctor is not on the shortlist.");

    private async Task MoveAsync(PatientCase c, CaseState state, string note, string byName)
    {
        c.State = state;
        c.Events.Add(new CaseEvent { State = state, ByName = byName, Note = note, At = time.GetUtcNow() });
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: {CaseService.Label(state)}");
    }
}
