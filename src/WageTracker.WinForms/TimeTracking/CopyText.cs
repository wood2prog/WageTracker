using WageTracker.Application.TimeTracking;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.TimeTracking;

/// <summary>Says what copying last week's hours did.</summary>
internal static class CopyText
{
    public static string Describe(IReadOnlyList<CopiedWeekDto> copied) => copied.Count == 0
        ? "There was nothing to copy. Everyone either has hours for that week already or had none the week before."
        : string.Join("\n\n", copied.Select(c => string.Join("\n",
            c.Skipped.Select(s => $"      Left out {s}").Prepend($"{c.EmployeeName}: {Formats.Hours(c.Hours)} hours copied"))));
}
