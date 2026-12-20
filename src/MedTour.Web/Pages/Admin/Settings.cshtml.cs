using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Admin;

public class SettingsModel(BusinessSettings settings, AuditLog audit) : AppPage
{
    public List<(SettingDef Def, long Value)> Values { get; private set; } = [];

    private async Task LoadAsync()
    {
        foreach (var def in BusinessSettings.All) Values.Add((def, await settings.GetAsync(def)));
    }

    public Task OnGetAsync() => LoadAsync();

    public async Task<IActionResult> OnPostAsync(Dictionary<string, long> values)
    {
        var ok = await TryAsync(async () =>
        {
            foreach (var def in BusinessSettings.All)
            {
                if (!values.TryGetValue(def.Key, out var value) || value == await settings.GetAsync(def)) continue;
                await settings.SetAsync(def, value);
                await audit.AddAsync(User.ToActor().Name, $"Setting {def.Key} set to {value}");
            }
        });
        if (!ok) { await LoadAsync(); return Page(); }
        Notice = "Settings saved.";
        return RedirectToPage();
    }
}
