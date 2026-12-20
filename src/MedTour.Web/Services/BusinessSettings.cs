using System.Globalization;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Services;

/// <summary>One definition of a business value: its key, label, default and allowed range.</summary>
public record SettingDef(string Key, string Label, long Default, long Min, long Max, bool UsedNow);

/// <summary>
/// The single source of truth for business values. Admins change them on /Admin/Settings;
/// the database holds the changed value, the default here applies until then.
/// Money is in minor units (cents).
/// </summary>
public class BusinessSettings(AppDb db)
{
    public static readonly SettingDef CodeMinutes = new("CodeMinutes", "Sign-in code lifetime (minutes)", 10, 2, 60, true);
    public static readonly SettingDef CodeAttempts = new("CodeAttempts", "Wrong attempts allowed per code", 5, 1, 20, true);
    public static readonly SettingDef CodesPerWindow = new("CodesPerWindow", "Codes a user can request within one code lifetime", 3, 1, 20, true);
    public static readonly SettingDef MaxUploadMb = new("MaxUploadMb", "Largest upload (MB)", 10, 1, 25, true);
    public static readonly SettingDef MaxVideoMb = new("MaxVideoMb", "Largest front-page video (MB)", 50, 1, 100, true);
    public static readonly SettingDef TestimonialsShown = new("TestimonialsShown", "Testimonials on the front page", 3, 1, 12, true);
    public static readonly SettingDef ShortlistSize = new("ShortlistSize", "Doctors on a shortlist", 3, 1, 10, true);
    public static readonly SettingDef ReplyHours = new("ReplyHours", "Expected reply time (hours)", 24, 1, 240, true);
    public static readonly SettingDef EnquiriesPerDay = new("EnquiriesPerDay", "Enquiries accepted from one email address in a day", 3, 1, 20, true);
    public static readonly SettingDef MaxReportsPerCase = new("MaxReportsPerCase", "Files per application", 30, 1, 200, true);
    public static readonly SettingDef MaxFormQuestions = new("MaxFormQuestions", "Extra questions on one treatment's enquiry form", 20, 1, 50, true);
    public static readonly SettingDef CallMinutes = new("CallMinutes", "Video call length (minutes)", 30, 10, 120, true);
    public static readonly SettingDef CallGapMinutes = new("CallGapMinutes", "Free time after each call (minutes)", 10, 0, 60, true);
    public static readonly SettingDef CallDaysAhead = new("CallDaysAhead", "How far ahead calls can be booked (days)", 14, 1, 60, true);
    public static readonly SettingDef CallSlotChoices = new("CallSlotChoices", "Call times a patient can suggest", 3, 1, 5, true);
    public static readonly SettingDef CallOpensMinutes = new("CallOpensMinutes", "Call room opens this many minutes early", 10, 0, 60, true);
    public static readonly SettingDef DepositUsdMinor = new("DepositUsdMinor", "Deposit (US cents)", 50_000, 0, 100_000_000, false);
    public static readonly SettingDef MaxConsultFeeUsdMinor = new("MaxConsultFeeUsdMinor", "Highest consult fee (US cents)", 10_000, 0, 10_000_000, true);

    public static readonly SettingDef[] All =
        [CodeMinutes, CodeAttempts, CodesPerWindow, MaxUploadMb, MaxVideoMb, TestimonialsShown, ShortlistSize, ReplyHours, EnquiriesPerDay, MaxReportsPerCase, MaxFormQuestions,
            CallMinutes, CallGapMinutes, CallDaysAhead, CallSlotChoices, CallOpensMinutes, DepositUsdMinor, MaxConsultFeeUsdMinor];

    public async Task<long> GetAsync(SettingDef def) =>
        await db.Settings.FindAsync(def.Key) is { } s ? long.Parse(s.Value, CultureInfo.InvariantCulture) : def.Default;

    public async Task SetAsync(SettingDef def, long value)
    {
        if (value < def.Min || value > def.Max)
            throw new RuleException($"{def.Label} must be between {def.Min} and {def.Max}.");
        var s = await db.Settings.FindAsync(def.Key);
        if (s is null) db.Settings.Add(s = new Setting { Key = def.Key });
        s.Value = value.ToString(CultureInfo.InvariantCulture);
        await db.SaveChangesAsync();
    }
}

/// <summary>A broken business rule; the message is safe to show to the user.</summary>
public class RuleException(string message) : Exception(message);
