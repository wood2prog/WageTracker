using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using WageTracker.Application;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.Infrastructure;
using WageTracker.WinForms.Restoring;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Security;
using WageTracker.WinForms.Setup;
using WinFormsApp = System.Windows.Forms.Application;

namespace WageTracker.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var services = new ServiceCollection()
            .AddWageTrackerApplication()
            .AddWageTrackerInfrastructure()
            .AddWageTrackerForms()
            .BuildServiceProvider();

        var errorLog = services.GetRequiredService<IErrorLog>();
        Ui.ErrorLog = errorLog;
        WinFormsApp.ThreadException += (_, e) => Ui.ShowError(null, e.Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            errorLog.Log("Unobserved task error", e.Exception);
            e.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            errorLog.Log("Unhandled error", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject.ToString()));

        var databasePath = services.GetRequiredService<StorageOptions>().DatabasePath;
        SavedLayout.File = Path.Combine(Path.GetDirectoryName(databasePath) ?? "", "layout.json");

        using var instance = SingleInstance.TryStart(databasePath);
        if (instance is null)
        {
            Ui.ShowInfo(null, "WageTracker is already open. Look for it on the taskbar.");
            return;
        }

        var wasOpened = false;
        try
        {
            // Restoring a backup replaces everything, so the app starts over with it.
            while (Open(services))
            {
                wasOpened = true;
                using var main = services.GetRequiredService<MainForm>();
                WinFormsApp.Run(main);
                if (!main.WasRestored)
                    break;
            }
        }
        catch (Exception ex)
        {
            Ui.ShowError(null, ex);
        }
        finally
        {
            if (wasOpened)
                Backup(services, errorLog);
        }
    }

    /// <summary>
    /// Asks for the password if there is one, and runs first-time setup when there are no settings yet. If the database can't be
    /// read, it offers to restore a backup.
    /// </summary>
    /// <returns>False if the user gave up, so the app should exit.</returns>
    private static bool Open(IServiceProvider services)
    {
        while (true)
        {
            try
            {
                var security = services.GetRequiredService<SecurityService>();
                if (!security.IsUnlocked)
                {
                    using var unlock = new UnlockForm(security, owner => Restore(services, owner));
                    if (unlock.ShowDialog() != DialogResult.OK)
                        return false;
                }
                return EnsureSettings(services);
            }
            catch (Exception ex) when (ex is SqliteException or InvalidDataException)
            {
                services.GetRequiredService<IErrorLog>().Log("The database can't be opened", ex);
                if (!Ui.AskYesNo(null, $"WageTracker can't read its records. The file may be damaged.\n\n{ex.Message}\n\nRestore them from a backup?")
                    || !Restore(services, null))
                    return false;
            }
        }
    }

    private static bool Restore(IServiceProvider services, IWin32Window? owner)
    {
        using var form = new RestoreForm(services.GetRequiredService<BackupService>(), usePreferences: false);
        return form.ShowDialog(owner) == DialogResult.OK;
    }

    /// <summary>Runs first-time setup when there are no settings yet.</summary>
    /// <returns>False if the user closed setup before it was saved.</returns>
    private static bool EnsureSettings(IServiceProvider services)
    {
        var settings = services.GetRequiredService<SettingsService>();
        if (Wait(settings.IsConfiguredAsync))
            return true;

        using (var setup = services.GetRequiredService<SetupForm>())
            setup.ShowDialog();

        return Wait(settings.IsConfiguredAsync);
    }

    /// <summary>Backs up the database as the app exits.</summary>
    private static void Backup(IServiceProvider services, IErrorLog errorLog)
    {
        try
        {
            if (Wait(services.GetRequiredService<BackupService>().BackupAsync).Warning is { } warning)
                Ui.ShowWarning(null, warning);
        }
        catch (Exception ex)
        {
            errorLog.Log("Backup failed", ex);
            Ui.ShowWarning(null, $"The database could not be backed up.\n\n{ex.Message}");
        }
    }

    /// <summary>
    /// Waits for async work outside a message loop. It runs on the thread pool, because once a form has been created the
    /// UI thread has a synchronization context that blocking on it would deadlock.
    /// </summary>
    private static T Wait<T>(Func<Task<T>> work) => Task.Run(work).GetAwaiter().GetResult();
}
