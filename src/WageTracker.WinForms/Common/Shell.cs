using System.ComponentModel;
using System.Diagnostics;

namespace WageTracker.WinForms.Common;

/// <summary>Opens files, folders, and emails in the programs Windows uses for them.</summary>
internal static class Shell
{
    /// <summary>Starts a program. Tests replace it so nothing opens.</summary>
    internal static Action<ProcessStartInfo> Start { get; set; } = info => Process.Start(info)?.Dispose();

    public static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }

    public static void OpenFile(string path) => Start(new ProcessStartInfo(path) { UseShellExecute = true });

    /// <summary>Opens the file's folder with the file selected.</summary>
    public static void ShowInFolder(string path) =>
        Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false });

    /// <summary>Starts an email in the default mail program. A file can't be attached this way.</summary>
    public static void StartEmail(string subject, string body)
    {
        try
        {
            Start(new ProcessStartInfo($"mailto:?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}")
            {
                UseShellExecute = true,
            });
        }
        catch (Win32Exception)
        {
            throw new InputException("Windows has no email program set up. Open your email yourself and attach the report from its folder.");
        }
    }
}
