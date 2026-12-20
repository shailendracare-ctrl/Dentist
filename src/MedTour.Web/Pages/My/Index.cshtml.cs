using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.My;

public class IndexModel(CaseService cases) : AppPage
{
    public List<PatientCase> Cases { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        Cases = [.. (await cases.WithDetails().Where(c => c.PatientUserId == me).ToListAsync()).OrderByDescending(c => c.Id)];
        // Nothing sent yet: the enquiry is the next step.
        return Cases.Count == 0 ? RedirectToPage("/Enquiry") : Page();
    }
}
