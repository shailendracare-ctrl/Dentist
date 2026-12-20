using System.Security.Cryptography;
using System.Text;
using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Services;

/// <summary>Single-use, expiring sign-in codes: the patient's only factor and the staff's second one.</summary>
public class SignInCodes(AppDb db, BusinessSettings settings, IEmailSender email, TimeProvider time)
{
    public async Task SendAsync(AppUser user)
    {
        var now = time.GetUtcNow();
        var minutes = await settings.GetAsync(BusinessSettings.CodeMinutes);
        var mine = await db.LoginCodes.Where(c => c.UserId == user.Id).ToListAsync();
        // Filtered in memory: SQLite (used by the tests) cannot compare DateTimeOffset.
        db.LoginCodes.RemoveRange(mine.Where(c => c.CreatedAt < now.AddMinutes(-minutes)));
        // Silently send nothing once the limit is reached, so codes cannot be used to flood a mailbox.
        if (mine.Count(c => c.CreatedAt >= now.AddMinutes(-minutes)) >= await settings.GetAsync(BusinessSettings.CodesPerWindow))
        {
            await db.SaveChangesAsync();
            return;
        }
        foreach (var old in mine) old.Used = true;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        db.LoginCodes.Add(new LoginCode { UserId = user.Id, CodeHash = Hash(user.Id, code), CreatedAt = now, ExpiresAt = now.AddMinutes(minutes) });
        await db.SaveChangesAsync();
        await email.SendAsync(user.Email!, "Your MedTour sign-in code", $"Your code is {code}. It works once and expires in {minutes} minutes.");
    }

    public async Task<bool> VerifyAsync(string userId, string? code)
    {
        var mine = await db.LoginCodes.Where(c => c.UserId == userId && !c.Used).ToListAsync();
        var current = mine.OrderByDescending(c => c.Id).FirstOrDefault();
        if (current is null || current.ExpiresAt < time.GetUtcNow()) return false;
        if (current.Attempts >= await settings.GetAsync(BusinessSettings.CodeAttempts)) return false;

        var ok = CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(current.CodeHash), Encoding.ASCII.GetBytes(Hash(userId, code?.Trim() ?? "")));
        if (ok) current.Used = true; else current.Attempts++;
        await db.SaveChangesAsync();
        return ok;
    }

    private static string Hash(string userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId + ":" + code)));
}
