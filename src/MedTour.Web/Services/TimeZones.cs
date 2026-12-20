using System.Globalization;

namespace MedTour.Web.Services;

public static class TimeZones
{
    /// <summary>IANA names, such as Asia/Kolkata: what a browser reports too.</summary>
    // Windows still hands out some old spellings; show the current ones.
    private static readonly Dictionary<string, string> Renamed = new()
    {
        ["Asia/Calcutta"] = "Asia/Kolkata", ["Asia/Katmandu"] = "Asia/Kathmandu", ["Asia/Saigon"] = "Asia/Ho_Chi_Minh",
        ["Asia/Rangoon"] = "Asia/Yangon", ["Europe/Kiev"] = "Europe/Kyiv",
    };

    public static readonly IReadOnlyList<string> All = Names();

    private static List<string> Names()
    {
        // On Windows each system zone stands for several IANA zones, one per region.
        var regions = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(c => c.Name.Split('-')[^1]).Where(r => r.Length == 2).Distinct().ToList();
        var names = new HashSet<string> { "UTC" };
        foreach (var zone in TimeZoneInfo.GetSystemTimeZones())
        {
            if (zone.HasIanaId) { names.Add(zone.Id); continue; }
            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var main)) names.Add(main);
            foreach (var region in regions)
                if (TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, region, out var local)) names.Add(local);
        }
        return [.. names.Select(n => Renamed.TryGetValue(n, out var now) && Known(now) ? now : n).Distinct().Order(StringComparer.Ordinal)];
    }

    public static TimeZoneInfo Find(string? id) =>
        !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;

    public static bool Known(string? id) => !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);

    /// <summary>A moment as written for someone in that zone, always labelled with the zone.</summary>
    public static string Show(DateTimeOffset at, string? zoneId)
    {
        var zone = Find(zoneId);
        return TimeZoneInfo.ConvertTime(at, zone).ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture)
            + " (" + (zone.Equals(TimeZoneInfo.Utc) ? "UTC" : zoneId) + ")";
    }
}
