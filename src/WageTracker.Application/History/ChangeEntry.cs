namespace WageTracker.Application.History;

/// <summary>One line of the change history. It is text, so it reads the same whatever is renamed or deleted later.</summary>
/// <param name="User">The Windows user who was signed in.</param>
/// <param name="About">The person's name, or the part of the app, such as "Settings".</param>
/// <param name="What">What changed, such as "Pay" or "Shift".</param>
/// <param name="Before">What it was, or null if it was added.</param>
/// <param name="After">What it is now, or null if it was removed.</param>
public sealed record ChangeEntry(DateTime At, string User, string About, string What, string? Before, string? After);
