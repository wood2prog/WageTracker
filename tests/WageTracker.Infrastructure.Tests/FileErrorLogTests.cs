using WageTracker.Infrastructure.Logging;

namespace WageTracker.Infrastructure.Tests;

public sealed class FileErrorLogTests : IDisposable
{
    private readonly TempDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private FileErrorLog Log => new(_db.Options);

    private string LogPath => Path.Combine(_db.Options.LogsFolder, FileErrorLog.FileName);

    private string OldLogPath => Path.Combine(_db.Options.LogsFolder, FileErrorLog.OldFileName);

    private static Exception Thrown(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    [Fact]
    public void Errors_are_appended_with_their_context_and_stack_trace()
    {
        Log.Log("Unexpected error", Thrown("First"));
        Log.Log("Backup failed", Thrown("Second"));

        var text = File.ReadAllText(LogPath);
        Assert.Contains("Unexpected error", text);
        Assert.Contains("System.InvalidOperationException: First", text);
        Assert.Contains(nameof(Thrown), text);
        Assert.Contains("Backup failed", text);
        Assert.True(text.IndexOf("First", StringComparison.Ordinal) < text.IndexOf("Second", StringComparison.Ordinal));
    }

    [Fact]
    public void A_full_log_is_moved_aside_and_replaces_the_old_one()
    {
        Directory.CreateDirectory(_db.Options.LogsFolder);
        File.WriteAllText(OldLogPath, "oldest");
        File.WriteAllText(LogPath, new string('x', (int)FileErrorLog.MaxBytes + 1));

        Log.Log("Unexpected error", Thrown("Fresh"));

        Assert.Equal(FileErrorLog.MaxBytes + 1, new FileInfo(OldLogPath).Length);
        var text = File.ReadAllText(LogPath);
        Assert.Contains("Fresh", text);
        Assert.DoesNotContain("xxx", text);
    }

    [Fact]
    public void A_log_that_cannot_be_written_is_ignored()
    {
        Directory.CreateDirectory(_db.Folder);
        File.WriteAllText(Path.Combine(_db.Folder, "blocked"), "");
        var log = new FileErrorLog(new StorageOptions { LogsFolder = Path.Combine(_db.Folder, "blocked") });

        log.Log("Unexpected error", Thrown("Lost"));
    }
}
