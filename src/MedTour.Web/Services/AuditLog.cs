using MedTour.Web.Data;

namespace MedTour.Web.Services;

public class AuditLog(AppDb db, TimeProvider time)
{
    public async Task AddAsync(string actor, string action)
    {
        db.Audit.Add(new AuditEntry { At = time.GetUtcNow(), Actor = actor, Action = action });
        await db.SaveChangesAsync();
    }
}
