using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Doctor;

public class CasesModel(AppDb db) : AppPage
{
    public List<ShortlistEntry> Entries { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var mine = await db.Shortlist.Include(e => e.Case).Include(e => e.Messages).Include(e => e.Doctor).ThenInclude(d => d.User)
            .Where(e => e.Doctor.UserId == me).ToListAsync();
        Entries = [.. mine.Where(e => ShortlistService.MayView(e.Case, e)).OrderByDescending(e => e.Id)];
    }
}
