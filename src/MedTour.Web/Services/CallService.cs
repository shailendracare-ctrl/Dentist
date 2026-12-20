using System.Globalization;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Services;

/// <summary>Booking video calls: free times, requests, bookings, outcomes, invitations and reminders.</summary>
public class CallService(AppDb db, BusinessSettings settings, IEmailSender email, AuditLog audit, TimeProvider time, IConfiguration config)
{
    /// <summary>Times the doctor can still be booked, from their weekly hours.</summary>
    public async Task<List<DateTimeOffset>> FreeSlotsAsync(DoctorProfile doctor)
    {
        var minutes = (int)await settings.GetAsync(BusinessSettings.CallMinutes);
        var gap = (int)await settings.GetAsync(BusinessSettings.CallGapMinutes);
        var days = (int)await settings.GetAsync(BusinessSettings.CallDaysAhead);
        var hours = await db.Set<CallHours>().Where(h => h.DoctorProfileId == doctor.Id).ToListAsync();
        var booked = await BookedAsync(doctor.Id);
        var zone = TimeZones.Find(doctor.TimeZone);
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var slots = new List<DateTimeOffset>();
        for (var d = 0; d <= days; d++)
        {
            var date = today.AddDays(d);
            foreach (var h in hours.Where(h => h.Day == date.DayOfWeek))
                for (var at = h.From.ToTimeSpan(); at + TimeSpan.FromMinutes(minutes) <= h.To.ToTimeSpan(); at += TimeSpan.FromMinutes(minutes + gap))
                {
                    var local = date.ToDateTime(TimeOnly.FromTimeSpan(at));
                    if (zone.IsInvalidTime(local)) continue;   // skipped by a daylight-saving change
                    var start = new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
                    if (start > now && !Clashes(booked, start, minutes, gap)) slots.Add(start);
                }
        }
        return [.. slots.Distinct().Order()];
    }

    private async Task<List<VideoCall>> BookedAsync(int doctorId) =>
        await db.Calls.Where(c => c.DoctorProfileId == doctorId && c.Status == CallStatus.Scheduled && c.Case.State != CaseState.Closed).ToListAsync();

    private static bool Clashes(List<VideoCall> booked, DateTimeOffset start, int minutes, int gap) =>
        booked.Any(c => start < c.StartsAt.AddMinutes(c.Minutes + gap) && c.StartsAt < start.AddMinutes(minutes + gap));

    public static bool CanBook(PatientCase c) =>
        c.ChosenEntryId is not null && c.State is CaseState.DoctorChosen or CaseState.ConsultScheduled or CaseState.ConsultDone;

    public static IReadOnlyList<DateTimeOffset> Requested(PatientCase c) =>
        [.. c.RequestedTimes.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => DateTimeOffset.Parse(t, CultureInfo.InvariantCulture))];

    public async Task RequestAsync(PatientCase c, string? zone, IReadOnlyList<string> times)
    {
        if (!CanBook(c)) throw new RuleException("A call cannot be arranged at this stage.");
        if (!TimeZones.Known(zone)) throw new RuleException("Choose your time zone.");
        var max = await settings.GetAsync(BusinessSettings.CallSlotChoices);
        if (times.Count == 0 || times.Count > max) throw new RuleException($"Tick between 1 and {max} times.");
        var free = await FreeSlotsAsync(ShortlistService.Chosen(c)!.Doctor);
        var chosen = times.Select(t => free.FirstOrDefault(f => f.ToString("o") == t)).ToList();
        if (chosen.Contains(default)) throw new RuleException("One of those times is no longer free. Choose again.");
        c.TimeZone = zone!;
        c.RequestedTimes = string.Join(';', chosen.Order().Select(t => t.ToString("o")));
        await db.SaveChangesAsync();
    }

    /// <summary><paramref name="local"/> is a time typed by the coordinator, read in <paramref name="zone"/>.</summary>
    public static DateTimeOffset FromLocal(DateTime local, string? zone)
    {
        if (!TimeZones.Known(zone)) throw new RuleException("Choose the time zone of the time you typed.");
        var z = TimeZones.Find(zone);
        if (z.IsInvalidTime(local)) throw new RuleException("That time does not exist in that zone (clocks change then).");
        return new DateTimeOffset(local, z.GetUtcOffset(local)).ToUniversalTime();
    }

    public async Task BookAsync(PatientCase c, DateTimeOffset start, CallPurpose purpose, string byName, string baseUrl)
    {
        if (!CanBook(c)) throw new RuleException("A call can be booked after the patient has chosen a doctor and any fee is paid.");
        if (!Enum.IsDefined(purpose)) throw new RuleException("Choose the purpose of the call.");
        if (start <= time.GetUtcNow()) throw new RuleException("Choose a time in the future.");
        var entry = ShortlistService.Chosen(c)!;
        var minutes = (int)await settings.GetAsync(BusinessSettings.CallMinutes);
        var gap = (int)await settings.GetAsync(BusinessSettings.CallGapMinutes);
        if (Clashes(await BookedAsync(entry.DoctorProfileId), start, minutes, gap))
            throw new RuleException("The doctor already has a call then.");
        var call = new VideoCall
        {
            DoctorProfileId = entry.DoctorProfileId, Doctor = entry.Doctor, Purpose = purpose, StartsAt = start,
            Minutes = minutes, RoomId = Guid.NewGuid(),
        };
        c.Calls.Add(call);
        c.RequestedTimes = "";
        if (c.State != CaseState.ConsultScheduled) Move(c, CaseState.ConsultScheduled, $"{Label(purpose)} booked", byName);
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: video call booked");
        await TellBothAsync(c, call, "Video call booked", baseUrl);
    }

    /// <summary>Done, missed or cancelled. Only a call that was held completes the consultation.</summary>
    public async Task FinishAsync(PatientCase c, int callId, CallStatus status, string? notes, string byName, string baseUrl)
    {
        var call = c.Calls.FirstOrDefault(x => x.Id == callId) ?? throw new RuleException("No such call.");
        if (status == CallStatus.Scheduled || !Enum.IsDefined(status)) throw new RuleException("Choose what happened.");
        var wasOpen = call.Status == CallStatus.Scheduled;
        if (!wasOpen && status != call.Status) throw new RuleException("That call is already closed.");
        call.Status = status;
        call.Notes = notes?.Trim() ?? "";
        if (wasOpen && c.State == CaseState.ConsultScheduled)
        {
            if (status == CallStatus.Done) Move(c, CaseState.ConsultDone, $"{Label(call.Purpose)} held", byName);
            else if (!c.Calls.Any(x => x.Status == CallStatus.Scheduled))
                Move(c, c.Calls.Any(x => x.Status == CallStatus.Done) ? CaseState.ConsultDone : CaseState.DoctorChosen,
                    $"{Label(call.Purpose)} {status.ToString().ToLowerInvariant()}", byName);
        }
        await db.SaveChangesAsync();
        await audit.AddAsync(byName, $"{c.Code}: video call {status.ToString().ToLowerInvariant()}");
        if (wasOpen && status == CallStatus.Cancelled) await TellBothAsync(c, call, "Video call cancelled", baseUrl);
    }

    public async Task<bool> IsOpenAsync(VideoCall call)
    {
        var early = await settings.GetAsync(BusinessSettings.CallOpensMinutes);
        var now = time.GetUtcNow();
        // Stays open for as long again after the planned end, for a call that runs over.
        return call.Status == CallStatus.Scheduled && now >= call.StartsAt.AddMinutes(-early) && now <= call.StartsAt.AddMinutes(call.Minutes * 2);
    }

    /// <summary>Sends the day-before and hour-before reminders that are due.</summary>
    public async Task SendRemindersAsync()
    {
        var now = time.GetUtcNow();
        var open = await db.Calls.Include(x => x.Case).ThenInclude(c => c.Patient).Include(x => x.Doctor).ThenInclude(d => d.User)
            .Where(x => x.Status == CallStatus.Scheduled && x.Case.State != CaseState.Closed).ToListAsync();
        var baseUrl = config["Site:BaseUrl"];
        foreach (var call in open)
        {
            var left = call.StartsAt - now;
            if (left <= TimeSpan.Zero) continue;
            var hour = left <= TimeSpan.FromHours(1) && call.HourReminderAt is null;
            var day = left > TimeSpan.FromHours(1) && left <= TimeSpan.FromHours(24) && call.DayReminderAt is null;
            if (!hour && !day) continue;
            if (hour) call.HourReminderAt = now; else call.DayReminderAt = now;
            await db.SaveChangesAsync();
            await TellBothAsync(call.Case, call, "Video call reminder", baseUrl);
        }
    }

    // Invitations carry the ID, the time and a link: never medical details.
    private async Task TellBothAsync(PatientCase c, VideoCall call, string subject, string? baseUrl)
    {
        await email.SendAsync(c.Patient.Email!, $"{subject}: {c.Code}",
            $"{subject} for {TimeZones.Show(call.StartsAt, c.TimeZone)}. Details: {baseUrl}/My/Case/{c.Code}");
        await email.SendAsync(call.Doctor.User.Email!, $"{subject}: {c.Code}",
            $"{subject} for {TimeZones.Show(call.StartsAt, call.Doctor.TimeZone)}. Details: {baseUrl}/Doctor/Case/{c.Code}");
    }

    private void Move(PatientCase c, CaseState state, string note, string byName) =>
        c.Events.Add(new CaseEvent { State = c.State = state, ByName = byName, Note = note, At = time.GetUtcNow() });

    public static string Label(CallPurpose p) => p switch
    {
        CallPurpose.FirstConsult => "First consultation",
        CallPurpose.FurtherConsult => "Further consultation",
        CallPurpose.BeforeTravel => "Call before travel",
        _ => "Follow-up call",
    };

    /// <summary>Opens WhatsApp with the message written, for the coordinator to send by hand. Null without a number.</summary>
    public static string? WhatsAppLink(string? phone, string message)
    {
        var digits = new string([.. (phone ?? "").Where(char.IsAsciiDigit)]);
        // A country code is needed, so very short or local-looking numbers get no link.
        return (phone ?? "").TrimStart().StartsWith('+') && digits.Length >= 8
            ? $"https://wa.me/{digits}?text={Uri.EscapeDataString(message)}" : null;
    }
}

/// <summary>Checks once a minute for reminders to send.</summary>
public class CallReminders(IServiceScopeFactory scopes, ILogger<CallReminders> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stopping))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<CallService>().SendRemindersAsync();
                }
                catch (Exception e) { log.LogError(e, "Sending call reminders failed"); }
            }
        }
        catch (OperationCanceledException) { }
    }
}
