using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Staff;

public class IndexModel(CaseService cases, BusinessSettings settings, TimeProvider time) : AppPage
{
    public record Row(PatientCase Case, int Unread, DateTimeOffset? Waiting, bool Overdue);
    public List<Row> Rows { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var late = time.GetUtcNow().AddHours(-await settings.GetAsync(BusinessSettings.ReplyHours));
        // Sorted in memory, which suits the pilot's number of cases.
        Rows = [.. (await cases.WithDetails().ToListAsync())
            .Select(c =>
            {
                var waiting = CaseService.WaitingSince(c);
                return new Row(c, c.State == CaseState.Closed ? 0 : c.Messages.Count(m => m.FromPatient && m.ReadAt is null)
                    + c.Shortlist.Sum(e => e.Messages.Count(m => m.FromDoctor && m.ReadAt is null)), waiting, waiting < late);
            })
            // Unread and overdue first; among those waiting, the longest wait first.
            .OrderBy(r => r.Case.State == CaseState.Closed)
            .ThenByDescending(r => r.Unread > 0 || r.Overdue)
            .ThenBy(r => r.Waiting ?? DateTimeOffset.MaxValue)
            .ThenByDescending(r => r.Case.Id)];
    }
}
