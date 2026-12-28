using WageTracker.Application.Abstractions;

namespace WageTracker.Application.Settings;

/// <summary>How the app itself behaves, such as how long backups are kept.</summary>
public sealed class PreferencesService(IAppPreferencesRepository preferences)
{
    public Task<AppPreferences> GetAsync() => preferences.GetAsync();

    public async Task SaveAsync(AppPreferences changed)
    {
        changed.EnsureValid();
        await preferences.SaveAsync(changed);
    }
}
