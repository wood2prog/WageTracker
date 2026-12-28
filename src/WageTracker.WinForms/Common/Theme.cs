namespace WageTracker.WinForms.Common;

/// <summary>The colors of the guided path. In Windows' high contrast mode they give way to the user's own.</summary>
internal static class Theme
{
    public static Color Accent => Pick(Color.FromArgb(22, 96, 168), SystemColors.Highlight);

    public static Color OnAccent => Pick(Color.White, SystemColors.HighlightText);

    public static Color Done => Pick(Color.FromArgb(28, 124, 84), SystemColors.WindowText);

    public static Color OnDone => Pick(Color.White, SystemColors.Window);

    public static Color Text => SystemColors.WindowText;

    public static Color Muted => Pick(Color.FromArgb(82, 99, 111), SystemColors.WindowText);

    public static Color Line => Pick(Color.FromArgb(180, 192, 200), SystemColors.WindowText);

    /// <summary>Behind something that needs an answer.</summary>
    public static Color Question => Pick(Color.FromArgb(255, 243, 214), SystemColors.Window);

    /// <summary>Behind something that is settled.</summary>
    public static Color Good => Pick(Color.FromArgb(228, 243, 235), SystemColors.Window);

    /// <summary>Behind a cell that can't be typed in.</summary>
    public static Color ReadOnly => Pick(Color.FromArgb(244, 246, 247), SystemColors.Window);

    private static Color Pick(Color normal, Color highContrast) => SystemInformation.HighContrast ? highContrast : normal;
}
