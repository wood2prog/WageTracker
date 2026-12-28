using WageTracker.Application.History;

namespace WageTracker.Application.Abstractions;

/// <summary>The history of changes. It is only ever added to.</summary>
public interface IChangeLog
{
    Task AddAsync(IReadOnlyList<ChangeEntry> changes);

    /// <summary>The newest changes that contain <paramref name="text"/>, newest first.</summary>
    Task<IReadOnlyList<ChangeEntry>> ListAsync(string text, int limit);
}

/// <summary>Who is using the app.</summary>
public interface ICurrentUser
{
    string Name { get; }
}
