using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Review;

public class IndexModel(AppDb db) : AppPage
{
    public List<DoctorProfile> Doctors { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var all = await db.Doctors.Include(d => d.User).Include(d => d.Treatments).ToListAsync();
        // Those waiting for a decision come first.
        Doctors = [.. all.OrderBy(d => d.Status != DoctorStatus.UnderReview).ThenBy(d => d.User.FullName)];
    }
}
