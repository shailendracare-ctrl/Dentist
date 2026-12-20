using Microsoft.AspNetCore.DataProtection;

namespace MedTour.Web.Services;

/// <summary>Remembers, in an encrypted cookie, who is between the first sign-in step and the code.</summary>
public class PendingSignIn(IDataProtectionProvider protection, BusinessSettings settings)
{
    private const string Cookie = "medtour.pending";
    private ITimeLimitedDataProtector Protector => protection.CreateProtector("pending-sign-in").ToTimeLimitedDataProtector();

    public async Task SetAsync(HttpContext http, string userId)
    {
        var life = TimeSpan.FromMinutes(await settings.GetAsync(BusinessSettings.CodeMinutes));
        http.Response.Cookies.Append(Cookie, Protector.Protect(userId, life),
            new CookieOptions { HttpOnly = true, Secure = http.Request.IsHttps, SameSite = SameSiteMode.Strict, MaxAge = life, IsEssential = true });
    }

    public string? Get(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(Cookie, out var value)) return null;
        try { return Protector.Unprotect(value); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    public void Clear(HttpContext http) => http.Response.Cookies.Delete(Cookie);
}
