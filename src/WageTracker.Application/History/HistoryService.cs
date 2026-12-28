using WageTracker.Application.Abstractions;

namespace WageTracker.Application.History;

/// <summary>Reads the change history.</summary>
public sealed class HistoryService(IChangeLog log)
{
    public const int PageSize = 500;

    /// <summary>The newest changes first, at most <see cref="PageSize"/> of them.</summary>
    /// <param name="containing">Only changes with this text in any part, or blank for all.</param>
    public Task<IReadOnlyList<ChangeEntry>> ListAsync(string? containing = null) => log.ListAsync(containing?.Trim() ?? "", PageSize);
}
