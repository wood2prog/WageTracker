using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Security;

/// <summary>A dialog with password boxes, which can be shown as they are typed.</summary>
internal abstract class PasswordDialog(string title) : DialogForm(title)
{
    private readonly List<TextBox> _boxes = [];

    protected TextBox PasswordField(string label)
    {
        var box = new TextBox { Width = 260, UseSystemPasswordChar = true, AccessibleName = label };
        _boxes.Add(box);
        return Field(label, box);
    }

    protected void ShowPasswordOption()
    {
        var show = new CheckBox { Text = "Show what I type", AutoSize = true };
        show.CheckedChanged += (_, _) => _boxes.ForEach(b => b.UseSystemPasswordChar = !show.Checked);
        Field("", show);
    }
}

/// <summary>Asks for one password and does something with it. A wrong one keeps the dialog open.</summary>
internal sealed class PasswordPrompt : PasswordDialog
{
    private readonly Func<string, Task> _use;
    private readonly TextBox _password;

    public PasswordPrompt(string title, string note, Func<string, Task> use)
        : base(title)
    {
        _use = use;
        _password = PasswordField("Password");
        ShowPasswordOption();
        Note(note);
    }

    protected override Task SaveAsync() => _use(_password.Text);
}

/// <summary>Asks for a new password, and the current one if there is one to give.</summary>
internal sealed class NewPasswordForm : PasswordDialog
{
    private readonly Func<string, string, string, Task> _save;
    private readonly TextBox? _current;
    private readonly TextBox _new;
    private readonly TextBox _repeat;

    /// <param name="save">Saves the current password, the new one, and the new one again.</param>
    public NewPasswordForm(string title, string note, bool askCurrent, Func<string, string, string, Task> save)
        : base(title)
    {
        _save = save;
        _current = askCurrent ? PasswordField("Current password") : null;
        _new = PasswordField("New password");
        _repeat = PasswordField("New password again");
        ShowPasswordOption();
        Note($"At least {SecurityService.MinPasswordLength} characters. A few unrelated words are easy to remember and hard to guess.");
        Note(note);
    }

    protected override Task SaveAsync() => _save(_current?.Text ?? "", _new.Text, _repeat.Text);
}

/// <summary>Shows the recovery code, the only time it can be seen, and closes only once the user says it is written down.</summary>
internal sealed class RecoveryCodeForm : DialogForm
{
    private readonly CheckBox _written = new() { Text = "I've written it down", AutoSize = true };

    public RecoveryCodeForm(string code)
        : base("Your recovery code")
    {
        var box = new TextBox { Text = code, ReadOnly = true, Width = 330, Font = new Font("Consolas", 12f), AccessibleName = "Recovery code" };
        Field("Recovery code", box);
        Note("If you forget the password, this code is the only other way in. Without either one, nobody can open your records, " +
            "not even the people who made WageTracker.");
        Note("Write it down or print it, and keep it somewhere safe that isn't this computer. It won't be shown again.");
        Field("", Build.Button("Copy", (_, _) => Clipboard.SetText(code)));
        Field("", _written);
        HideCancel();
    }

    protected override Task SaveAsync() =>
        _written.Checked ? Task.CompletedTask : throw new InputException("Write the code down first, then tick the box.");

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (DialogResult == DialogResult.OK || e.CloseReason != CloseReason.UserClosing)
            return;
        e.Cancel = true;
        Ui.ShowWarning(this, "Write the code down first, then tick the box.");
    }
}

/// <summary>Asks for the password before anything is shown: when the app starts, and after it locked itself.</summary>
internal sealed class UnlockForm : PasswordDialog
{
    private readonly SecurityService _security;
    private readonly TextBox _password;

    /// <param name="restore">Restores a backup instead and returns whether it did, or null if that isn't offered here.</param>
    public UnlockForm(SecurityService security, Func<IWin32Window, bool>? restore = null)
        : base("Unlock WageTracker")
    {
        _security = security;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        NameButtons("Unlock", "Close WageTracker");

        _password = PasswordField("Password");
        ShowPasswordOption();
        Note("Forgot it? Type your recovery code instead.");
        if (restore is not null)
        {
            Field("", Build.Button("Restore from a backup...", (_, _) =>
            {
                if (!restore(this))
                    return;
                DialogResult = DialogResult.OK;
                Close();
            }));
        }
    }

    protected override async Task SaveAsync()
    {
        var typed = _password.Text;
        var result = await _security.UnlockAsync(typed);
        if (result == UnlockResult.Wrong)
        {
            _password.SelectAll();
            _password.Focus();
            throw new InputException("That isn't the password. Check that Caps Lock is off, then try again.");
        }
        if (result != UnlockResult.RecoveryCode)
            return;

        using var form = new NewPasswordForm("Choose a new password", "Your recovery code stays the same.", askCurrent: false,
            (_, password, repeated) => _security.ChangePasswordAsync(typed, password, repeated));
        form.ShowDialog(this);
    }
}

/// <summary>The steps for adding a password, offered on the home screen and in settings.</summary>
internal static class AddPassword
{
    /// <returns>Whether a password was added.</returns>
    public static bool Run(IWin32Window owner, SecurityService security)
    {
        ProtectionResult? result = null;
        using (var form = new NewPasswordForm("Add a password",
            "You'll type it each time WageTracker opens. Your records and their backups are encrypted with it. The reports aren't, so your " +
            "accountant can open them.",
            askCurrent: false, async (_, password, repeated) => result = await security.AddPasswordAsync(password, repeated)))
            if (form.ShowDialog(owner) != DialogResult.OK || result is null)
                return false;

        using (var form = new RecoveryCodeForm(result.RecoveryCode))
            form.ShowDialog(owner);
        if (result.BackupsNotEncrypted.Count > 0)
            Ui.ShowWarning(owner, "The older backups here couldn't be reached or encrypted, so anyone can still open them. Delete them if you don't need them:\n\n"
                + string.Join("\n", result.BackupsNotEncrypted));
        return true;
    }
}
