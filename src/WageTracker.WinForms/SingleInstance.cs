using System.Security.Cryptography;
using System.Text;

namespace WageTracker.WinForms;

/// <summary>Allows one running copy for each database, since two could overwrite each other's changes.</summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    /// <returns>Null if another copy already has the database open. Dispose the result when the app closes.</returns>
    public static SingleInstance? TryStart(string databasePath)
    {
        // Global, so it also covers the same account signed in twice, such as through Remote Desktop.
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(databasePath).ToUpperInvariant())))[..16];
        var mutex = new Mutex(initiallyOwned: false, $@"Global\WageTracker-{id}", out var isFirst);
        if (isFirst)
            return new SingleInstance(mutex);
        mutex.Dispose();
        return null;
    }

    public void Dispose() => _mutex.Dispose();
}
