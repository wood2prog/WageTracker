using Microsoft.Extensions.DependencyInjection;
using WageTracker.WinForms.Settings;
using WageTracker.WinForms.Setup;

namespace WageTracker.WinForms;

internal static class DependencyInjection
{
    /// <summary>Registers the windows that are opened with their services.</summary>
    public static IServiceCollection AddWageTrackerForms(this IServiceCollection services)
    {
        services.AddTransient<MainForm>();
        services.AddTransient<SetupForm>();
        services.AddTransient<SettingsForm>();
        services.AddSingleton<Func<SettingsForm>>(sp => sp.GetRequiredService<SettingsForm>);
        return services;
    }
}
