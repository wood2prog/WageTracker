using WageTracker.Application.Abstractions;

namespace WageTracker.Application.History;

/// <summary>Writes changes to the history with the time and the Windows user.</summary>
public sealed class ChangeRecorder(IChangeLog log, ICurrentUser user, IClock clock)
{
    /// <summary>Records one change. Nothing is written if <paramref name="before"/> and <paramref name="after"/> are the same.</summary>
    public Task RecordAsync(string about, string what, string? before, string? after) =>
        before == after ? Task.CompletedTask : log.AddAsync([new ChangeEntry(clock.Now, user.Name, about, what, before, after)]);

    /// <summary>Records each part that differs. A part missing on one side was added or removed.</summary>
    internal async Task RecordAsync(string about, IReadOnlyList<Part> before, IReadOnlyList<Part> after)
    {
        var (old, current) = (before.ToDictionary(p => p.Key), after.ToDictionary(p => p.Key));
        var changes = after.Concat(before.Where(p => !current.ContainsKey(p.Key)))
            .Select(p => (What: p.Name, Before: old.GetValueOrDefault(p.Key)?.Value, After: current.GetValueOrDefault(p.Key)?.Value))
            .Where(c => c.Before != c.After)
            .Select(c => new ChangeEntry(clock.Now, user.Name, about, c.What, c.Before, c.After))
            .ToList();
        if (changes.Count > 0)
            await log.AddAsync(changes);
    }
}

/// <summary>One thing about a record, in words.</summary>
/// <param name="Key">Matches the part before and after a change, even if its name changed.</param>
internal sealed record Part(string Key, string Name, string? Value)
{
    public Part(string name, string? value)
        : this(name, name, value)
    {
    }
}
