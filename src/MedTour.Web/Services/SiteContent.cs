using MedTour.Web.Data;

namespace MedTour.Web.Services;

public record Contacts(string Phone, string WhatsApp, string Email, string Address)
{
    public bool Any => (Phone + WhatsApp + Email + Address).Length > 0;
}

/// <summary>What the admin puts on the public site. Nothing is shown until it has been entered.</summary>
public class SiteContent(AppDb db)
{
    private async Task<string> GetAsync(string key) => (await db.Settings.FindAsync("site." + key))?.Value ?? "";

    private async Task SetAsync(string key, string value)
    {
        var s = await db.Settings.FindAsync("site." + key);
        if (s is null) db.Settings.Add(s = new Setting { Key = "site." + key });
        s.Value = value;
    }

    public async Task<Contacts> ContactsAsync() =>
        new(await GetAsync("phone"), await GetAsync("whatsapp"), await GetAsync("email"), await GetAsync("address"));

    public async Task SaveContactsAsync(Contacts c)
    {
        await SetAsync("phone", c.Phone);
        await SetAsync("whatsapp", c.WhatsApp);
        await SetAsync("email", c.Email);
        await SetAsync("address", c.Address);
        await db.SaveChangesAsync();
    }

    public async Task<(string StoredName, string ContentType)?> VideoAsync() =>
        await GetAsync("video") is { Length: > 0 } name ? (name, await GetAsync("videoType")) : null;

    /// <summary>True once a video has been uploaded or removed here, so a sample is never put back.</summary>
    public async Task<bool> VideoChosenAsync() => await db.Settings.FindAsync("site.video") is not null;

    public async Task SetVideoAsync(string storedName, string contentType)
    {
        await SetAsync("video", storedName);
        await SetAsync("videoType", contentType);
        await db.SaveChangesAsync();
    }
}
