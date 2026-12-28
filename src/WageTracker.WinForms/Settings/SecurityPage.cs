using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Security;

namespace WageTracker.WinForms.Settings;

/// <summary>Adds, changes, or removes the password, and sets when the app locks itself. Changes are saved as they are made.</summary>
internal sealed class SecurityPage : UserControl
{
    private readonly SecurityService _security;
    private readonly PreferencesService _preferences;
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(600, 0), Margin = new Padding(3, 3, 3, 10) };
    private readonly Button _add;
    private readonly Button _change;
    private readonly Button _newCode;
    private readonly Button _remove;
    private readonly FlowLayoutPanel _lockRow;
    private readonly ComboBox _lockAfter = Build.DropDown(180);
    private bool _loading;

    public SecurityPage(SecurityService security, PreferencesService preferences)
    {
        _security = security;
        _preferences = preferences;
        _add = Build.Button("Add a password...", OnAdd);
        _change = Build.Button("Change the password...", OnChange);
        _newCode = Build.Button("Get a new recovery code...", OnNewCode);
        _remove = Build.Button("Remove the password...", OnRemove);
        _lockRow = Build.Row(Build.Text("Ask for it again after"), _lockAfter);
        _lockAfter.SelectedIndexChanged += OnLockAfter;

        var rows = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        rows.Controls.AddRange([_status, _add, _lockRow, _change, _newCode, _remove]);
        Controls.Add(rows);
    }

    public async Task ReloadAsync()
    {
        var isProtected = _security.IsProtected;
        _status.Text = isProtected
            ? "WageTracker has a password. Your records and backups are encrypted, so nobody can read them without it or your recovery code."
            : "WageTracker has no password. Anyone who uses this Windows account can open it, and anyone who gets a copy of a backup can " +
                "read everyone's name and pay.\n\nWith a password, your records and backups are encrypted. The reports for your accountant aren't.";
        _add.Visible = !isProtected;
        _change.Visible = _newCode.Visible = _remove.Visible = _lockRow.Visible = isProtected;

        var minutes = (await _preferences.GetAsync()).LockAfterMinutes;
        _loading = true;
        _lockAfter.SetChoices(new[] { 5, 15, 30, 60, minutes }.Where(m => m > 0).Distinct().Order()
            .Select(m => new Choice<int>($"{m} minutes without use", m)).Append(new Choice<int>("Never, only when it opens", 0)));
        _lockAfter.Select(minutes);
        _loading = false;
    }

    private async void OnAdd(object? sender, EventArgs e)
    {
        if (AddPassword.Run(this, _security))
            await Ui.RunAsync(this, ReloadAsync);
    }

    private void OnChange(object? sender, EventArgs e)
    {
        using var form = new NewPasswordForm("Change the password",
            "Your recovery code stays the same. Backups made before now still open with the password they were made with.",
            askCurrent: true, _security.ChangePasswordAsync);
        if (form.ShowDialog(this) == DialogResult.OK)
            Ui.ShowInfo(this, "The password was changed.");
    }

    private void OnNewCode(object? sender, EventArgs e)
    {
        string? code = null;
        using (var form = new PasswordPrompt("Get a new recovery code",
            "The code you have now stops working, except for backups that were already made.",
            async password => code = await _security.ReplaceRecoveryCodeAsync(password)))
            if (form.ShowDialog(this) != DialogResult.OK || code is null)
                return;
        using var show = new RecoveryCodeForm(code);
        show.ShowDialog(this);
    }

    private async void OnRemove(object? sender, EventArgs e)
    {
        using (var form = new PasswordPrompt("Remove the password",
            "Your records will no longer be encrypted. Backups that were already made still need the password, so keep it.",
            _security.RemovePasswordAsync))
            if (form.ShowDialog(this) != DialogResult.OK)
                return;
        await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnLockAfter(object? sender, EventArgs e)
    {
        if (!_loading)
            await Ui.RunAsync(this, async () =>
                await _preferences.SaveAsync(await _preferences.GetAsync() with { LockAfterMinutes = _lockAfter.SelectedValue<int>() }));
    }
}
