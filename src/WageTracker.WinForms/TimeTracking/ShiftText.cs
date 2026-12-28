using System.Globalization;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.TimeTracking;

/// <summary>Reads a shift the way people type one, such as "8", "4:30 pm", and "30".</summary>
internal static class ShiftText
{
    /// <summary>
    /// Reads a shift that starts on <paramref name="day"/>. An end at or before the start is on the next day. An end typed without
    /// am or pm is the first such time after the start, so 8 to 4:30 ends in the afternoon.
    /// </summary>
    public static (DateTime Start, DateTime End, int BreakMinutes) Read(DateOnly day, string? start, string? end, string? breakMinutes)
    {
        if (!TryParseTime(start, out var from, out _))
            throw new InputException($"Enter when the shift on {day:dddd, MMM d} started, such as 8 or 8:30 am.");
        if (!TryParseTime(end, out var to, out var isAmbiguous))
            throw new InputException($"Enter when the shift on {day:dddd, MMM d} ended, such as 4:30 pm.");
        var minutes = 0;
        if (!string.IsNullOrWhiteSpace(breakMinutes)
            && !int.TryParse(breakMinutes.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out minutes))
            throw new InputException("Enter the unpaid break as whole minutes, such as 30, or leave it blank.");

        var length = Length(from, to);
        if (isAmbiguous && Length(from, to.AddHours(12)) is var other && other < length)
            length = other;
        var startsAt = day.ToDateTime(from);
        return (startsAt, startsAt + length, minutes);
    }

    /// <param name="isAmbiguous">Whether it could be morning or afternoon, because neither was typed.</param>
    public static bool TryParseTime(string? text, out TimeOnly time, out bool isAmbiguous)
    {
        (time, isAmbiguous) = (default, false);
        var typed = (text ?? "").Replace(" ", "").Replace(".", "").ToLowerInvariant();
        bool? isAfternoon = null;
        foreach (var (suffix, afternoon) in new[] { ("am", false), ("pm", true), ("a", false), ("p", true) })
        {
            if (!typed.EndsWith(suffix, StringComparison.Ordinal))
                continue;
            isAfternoon = afternoon;
            typed = typed[..^suffix.Length];
            break;
        }

        // "830" and "1630" are times without the colon.
        var colon = typed.IndexOf(':');
        var (hourText, minuteText) = colon >= 0 ? (typed[..colon], typed[(colon + 1)..])
            : typed.Length is 3 or 4 ? (typed[..^2], typed[^2..])
            : (typed, "00");
        if (hourText.Length is 0 or > 2 || minuteText.Length != 2
            || !int.TryParse(hourText, NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
            || !int.TryParse(minuteText, NumberStyles.None, CultureInfo.InvariantCulture, out var minute)
            || hour > 23 || minute > 59 || (isAfternoon is not null && hour is (0 or > 12)))
            return false;

        if (isAfternoon is { } pm)
            hour = hour % 12 + (pm ? 12 : 0);
        else
            isAmbiguous = hour is >= 1 and <= 12 && !(hourText.Length == 2 && hourText[0] == '0');
        time = new TimeOnly(hour, minute);
        return true;
    }

    /// <summary>The time from one to the next, a whole day if they are the same.</summary>
    private static TimeSpan Length(TimeOnly from, TimeOnly to)
    {
        var length = to - from; // wraps past midnight
        return length == TimeSpan.Zero ? TimeSpan.FromDays(1) : length;
    }
}
