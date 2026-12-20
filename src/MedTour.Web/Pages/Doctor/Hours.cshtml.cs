using System.Security.Claims;
using MedTour.Web.Data;
using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Pages.Doctor;

public class HoursModel(AppDb db) : AppPage
{
    public DoctorProfile Doctor { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync() => await LoadAsync() ? Page() : NotFound();

    public async Task<IActionResult> OnPostAddAsync(string? zone, DayOfWeek day, TimeOnly? from, TimeOnly? to)
    {
        if (!await LoadAsync()) return NotFound();
        if (!await TryAsync(async () =>
        {
            if (!TimeZones.Known(zone)) throw new RuleException("Choose your time zone.");
            if (!Enum.IsDefined(day) || from is null || to is null || from >= to) throw new RuleException("The end must be after the start.");
            if (Doctor.CallHours.Any(h => h.Day == day && from < h.To && h.From < to)) throw new RuleException("Those hours overlap ones you have.");
            Doctor.TimeZone = zone!;
            Doctor.CallHours.Add(new CallHours { Day = day, From = from.Value, To = to.Value });
            await db.SaveChangesAsync();
        })) return Page();
        Notice = "Hours added.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemoveAsync(int id)
    {
        if (!await LoadAsync()) return NotFound();
        if (Doctor.CallHours.FirstOrDefault(h => h.Id == id) is { } hours)
        {
            db.Remove(hours);
            await db.SaveChangesAsync();
        }
        return RedirectToPage();
    }

    private async Task<bool> LoadAsync()
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var doctor = await db.Doctors.Include(d => d.CallHours).SingleOrDefaultAsync(d => d.UserId == me);
        if (doctor is null) return false;
        Doctor = doctor;
        return true;
    }
}
