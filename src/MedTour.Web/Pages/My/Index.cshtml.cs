using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.My;

public class IndexModel(CaseService cases) : AppPage
{
    public List<PatientCase> Cases { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        Cases = [.. (await cases.WithDetails().Where(c => c.PatientUserId == me).ToListAsync()).OrderByDescending(c => c.Id)];
    }
}
