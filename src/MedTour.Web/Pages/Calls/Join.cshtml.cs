using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Calls;

/// <summary>Only the patient, the chosen doctor and coordinating staff; anyone else sees "not found".</summary>
[Authorize]
public class JoinModel(AppDb db, CallService calls, AuditLog audit, IServiceProvider services) : AppPage
{
    public VideoCall Call { get; private set; } = null!;
    public bool Open { get; private set; }
    public string Zone { get; private set; } = "";
    public bool Staff => User.IsInRole(Roles.Admin) || User.IsInRole(Roles.Coordinator);
    private ICommsTokens? Tokens => services.GetService<ICommsTokens>();
    public bool VideoConnected => Tokens is not null;
    private string _name = "";

    public async Task<IActionResult> OnGetAsync(int id) => await LoadAsync(id) ? Page() : NotFound();

    /// <summary>Checked again on every request: who is asking, and that the room is open.</summary>
    public async Task<IActionResult> OnPostTokenAsync(int id)
    {
        if (!await LoadAsync(id) || !Open || Tokens is not { } tokens) return NotFound();
        var user = await db.Users.SingleAsync(u => u.Id == User.FindFirstValue(ClaimTypes.NameIdentifier));
        var access = await tokens.IssueAsync(user.CommsUserId);
        user.CommsUserId = access.UserId;
        await db.SaveChangesAsync();
        await audit.AddAsync(user.Email!, $"{Call.Case.Code}: joined video call {Call.Id}");
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { token = access.Token, room = Call.RoomId, name = _name });
    }

    /// <summary>The coordinator's notes, saved without leaving the call.</summary>
    public async Task<IActionResult> OnPostNotesAsync(int id, string? notes)
    {
        if (!Staff || !await LoadAsync(id)) return NotFound();
        if (notes?.Length > CaseService.MaxMessageLength) return BadRequest();
        Call.Notes = notes?.Trim() ?? "";
        await db.SaveChangesAsync();
        return new OkResult();
    }

    private async Task<bool> LoadAsync(int id)
    {
        var call = await db.Calls.Include(x => x.Doctor).ThenInclude(d => d.User)
            .Include(x => x.Case).ThenInclude(c => c.Shortlist).SingleOrDefaultAsync(x => x.Id == id);
        if (call is null) return false;
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        // Staff are shown as "Coordinator" so their sign-in email is not revealed.
        if (User.IsInRole(Roles.Patient) && call.Case.PatientUserId == me) (Zone, _name) = (call.Case.TimeZone, call.Case.Name);
        else if (User.IsInRole(Roles.Doctor) && call.Doctor.UserId == me
                 && call.Case.Shortlist.FirstOrDefault(e => e.DoctorProfileId == call.DoctorProfileId) is { } entry
                 && ShortlistService.MayView(call.Case, entry)) (Zone, _name) = (call.Doctor.TimeZone, call.Doctor.User.FullName);
        else if (Staff) _name = "Coordinator";
        else return false;
        Call = call;
        Open = call.Case.State != CaseState.Closed && await calls.IsOpenAsync(call);
        return true;
    }
}
