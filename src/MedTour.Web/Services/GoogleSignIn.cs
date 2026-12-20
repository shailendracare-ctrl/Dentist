using System.Security.Claims;
using System.Text.Json;
using MedTour.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Identity;

namespace MedTour.Web.Services;

/// <summary>
/// Google sign-in for staff. It never creates an account: an admin adds coordinators and admins,
/// and doctors register, before they can use it.
/// </summary>
public class GoogleSignIn(UserManager<AppUser> users)
{
    public const string Scheme = "Google";

    public static void Configure(OAuthOptions o, string clientId, string clientSecret)
    {
        o.ClientId = clientId;
        o.ClientSecret = clientSecret;
        o.SignInScheme = IdentityConstants.ExternalScheme;
        o.CallbackPath = "/signin-google";
        o.AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        o.TokenEndpoint = "https://oauth2.googleapis.com/token";
        o.UserInformationEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";
        o.UsePkce = true;
        o.Scope.Add("openid");
        o.Scope.Add("email");
        o.AdditionalAuthorizationParameters["prompt"] = "select_account";
        o.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "sub");
        o.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
        o.ClaimActions.MapJsonKey("email_verified", "email_verified");
        o.ClaimActions.MapJsonKey("hd", "hd");
        o.Events.OnCreatingTicket = async ctx =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ctx.Options.UserInformationEndpoint);
            request.Headers.Authorization = new("Bearer", ctx.AccessToken);
            using var response = await ctx.Backchannel.SendAsync(request, ctx.HttpContext.RequestAborted);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            ctx.RunClaimActions(json.RootElement);
        };
        o.Events.OnRemoteFailure = ctx =>
        {
            ctx.Response.Redirect("/Account/ExternalLogin?failed=true");
            ctx.HandleResponse();
            return Task.CompletedTask;
        };
    }

    /// <summary>The staff account this Google identity may use, or null.</summary>
    public async Task<AppUser?> ResolveAsync(ClaimsPrincipal google)
    {
        var subject = google.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(subject)) return null;

        var user = await users.FindByLoginAsync(Scheme, subject);
        if (user is null)
        {
            // First use: match by email, and only where Google is the authority for that address
            // (Gmail, or a Google Workspace domain).
            var email = google.FindFirstValue(ClaimTypes.Email);
            var verified = string.Equals(google.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
            if (email is null || !verified
                || !(email.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) || google.HasClaim(c => c.Type == "hd")))
                return null;
            user = await users.FindByEmailAsync(email);
            if (user is null || !await IsStaffAsync(user)) return null;
            // Already tied to another Google account: do not move it.
            if ((await users.GetLoginsAsync(user)).Any(l => l.LoginProvider == Scheme)) return null;
            // A password set before anyone proved they own this address may be a stranger's: drop it.
            if (!user.EmailConfirmed)
            {
                if (await users.HasPasswordAsync(user)) await users.RemovePasswordAsync(user);
                await users.UpdateSecurityStampAsync(user);
                user.EmailConfirmed = true;
                await users.UpdateAsync(user);
            }
            await users.AddLoginAsync(user, new UserLoginInfo(Scheme, subject, Scheme));
        }
        return !user.Disabled && await IsStaffAsync(user) && !await users.IsLockedOutAsync(user) ? user : null;
    }

    private async Task<bool> IsStaffAsync(AppUser user) =>
        (await users.GetRolesAsync(user)).Any(r => r is Roles.Admin or Roles.Coordinator or Roles.Doctor);
}
