using System.Globalization;
using System.Reflection;
using WageTracker.Application.Abstractions;

namespace WageTracker.Infrastructure.Logging;

/// <summary>
/// Appends errors to "WageTracker.log" in <see cref="StorageOptions.LogsFolder"/>. When the file passes
/// <see cref="MaxBytes"/> it is renamed to "WageTracker.old.log", replacing the previous one, so at most two files are kept.
/// </summary>
public sealed class FileErrorLog(StorageOptions options) : IErrorLog
{
    public const long MaxBytes = 1024 * 1024;
    public const string FileName = "WageTracker.log";
    public const string OldFileName = "WageTracker.old.log";

    private static readonly string Version =
        Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "unknown";

    private readonly Lock _lock = new();

    public string Folder => options.LogsFolder;

    public void Log(string context, Exception error)
    {
        var entry = $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} [{Version}] {context}"
            + $"{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}";
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Folder);
                var path = Path.Combine(Folder, FileName);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    File.Move(path, Path.Combine(Folder, OldFileName), overwrite: true);
                File.AppendAllText(path, entry);
            }
        }
        catch (Exception)
        {
            // Logging must never turn one error into two.
        }
    }
}
