using System.ComponentModel;
using WageTracker.Application.Settings;
using WinFormsApp = System.Windows.Forms.Application;

namespace WageTracker.WinForms.Security;

/// <summary>
/// Hides every window and asks for the password once nobody has used the app for a while. Windows are only hidden, so nothing
/// that was being typed is lost.
/// </summary>
internal sealed class IdleLock : IMessageFilter, IDisposable
{
    private const int KeyDown = 0x100, SystemKeyDown = 0x104, MouseMove = 0x200, MouseFirst = 0x201, MouseLast = 0x20E;

    private readonly SecurityService _security;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 5_000 };
    private long _lastUse = Environment.TickCount64;
    private Point _lastMouse;
    private bool _isLocked;

    public IdleLock(SecurityService security)
    {
        _security = security;
        _timer.Tick += (_, _) => LockIfIdle(Environment.TickCount64);
        _timer.Start();
        WinFormsApp.AddMessageFilter(this);
    }

    /// <summary>Minutes without use before locking, or 0 for never.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minutes { get; set; }

    public bool PreFilterMessage(ref Message m)
    {
        // Windows sends mouse moves that don't move, such as when a window appears under the pointer.
        if (m.Msg is KeyDown or SystemKeyDown or (>= MouseFirst and <= MouseLast)
            || (m.Msg == MouseMove && Control.MousePosition != _lastMouse))
        {
            _lastUse = Environment.TickCount64;
            _lastMouse = Control.MousePosition;
        }
        return false;
    }

    /// <param name="now">Milliseconds, as <see cref="Environment.TickCount64"/> counts them.</param>
    internal void LockIfIdle(long now)
    {
        if (Minutes > 0 && now - _lastUse >= Minutes * 60_000L)
            Lock();
    }

    /// <summary>Locks now, if there is a password.</summary>
    public void Lock()
    {
        if (_isLocked || !_security.IsProtected)
            return;
        _isLocked = true;
        // Hiding a dialog would close it, so the windows turn invisible instead.
        var windows = WinFormsApp.OpenForms.Cast<Form>().Where(f => f.Visible).Select(f => (Form: f, f.Opacity)).ToList();
        windows.ForEach(w => w.Form.Opacity = 0);

        DialogResult result;
        using (var unlock = new UnlockForm(_security))
            result = unlock.ShowDialog();
        if (result != DialogResult.OK)
        {
            WinFormsApp.Exit(); // the windows stay hidden while they close
            return;
        }

        windows.ForEach(w => w.Form.Opacity = w.Opacity);
        _lastUse = Environment.TickCount64;
        _isLocked = false;
    }

    public void Dispose()
    {
        WinFormsApp.RemoveMessageFilter(this);
        _timer.Dispose();
    }
}
