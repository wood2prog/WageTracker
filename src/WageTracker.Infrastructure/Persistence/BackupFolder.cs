using System.Globalization;
using WageTracker.Application.Abstractions;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// The names of backups. "WageTracker yyyy-MM-dd HH-mm-ss" is an automatic backup, which may be pruned, and "WageTracker replaced
/// yyyy-MM-dd HH-mm-ss" is what was in use before a backup was restored, which never is.
/// </summary>
internal static class BackupFolder
{
    private const string Prefix = "WageTracker ";
    private const string ReplacedPrefix = "WageTracker replaced ";
    private const string TimestampFormat = "yyyy-MM-dd HH-mm-ss";

    public static string NameFor(DateTime taken, bool isProtected, bool wasReplaced = false) =>
        (wasReplaced ? ReplacedPrefix : Prefix) + taken.ToString(TimestampFormat, CultureInfo.InvariantCulture)
        + (isProtected ? DatabaseFile.ProtectedExtension : DatabaseFile.PlainExtension);

    /// <summary>The backups in a folder, newest first. Files with any other name are left out.</summary>
    public static List<BackupFileDto> List(string folder)
    {
        var backups = new List<BackupFileDto>();
        foreach (var path in Directory.Exists(folder) ? Directory.GetFiles(folder, Prefix + "*") : [])
        {
            var extension = Path.GetExtension(path);
            var name = Path.GetFileNameWithoutExtension(path);
            var wasReplaced = name.StartsWith(ReplacedPrefix, StringComparison.Ordinal);
            var prefix = wasReplaced ? ReplacedPrefix : Prefix;
            if (extension is DatabaseFile.PlainExtension or DatabaseFile.ProtectedExtension
                && name.StartsWith(prefix, StringComparison.Ordinal)
                && DateTime.TryParseExact(name[prefix.Length..], TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken))
                backups.Add(new BackupFileDto(path, taken, extension == DatabaseFile.ProtectedExtension, wasReplaced));
        }
        return backups.OrderByDescending(b => b.Taken).ToList();
    }
}
