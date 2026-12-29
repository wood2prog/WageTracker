using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Security;

namespace WageTracker.WinForms.Restoring;

/// <summary>
/// Lists the backups and puts one in place of everything in the app. It closes with OK once that is done, and the caller has to load
/// everything again.
/// </summary>
internal sealed class RestoreForm : AppForm
{
    private readonly BackupService _backups;
    private readonly bool _usePreferences;
    private readonly DataGridView _grid;
    private readonly Label _empty = new()
    {
        Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 8, 0, 8), Visible = false,
        Text = "There are no backups in the usual folder. If you have one somewhere else, such as on a USB drive, choose the file.",
    };

    /// <param name="usePreferences">False if the database can't be read, so its backup folders aren't known.</param>
    public RestoreForm(BackupService backups, bool usePreferences = true)
    {
        _backups = backups;
        _usePreferences = usePreferences;
        Text = "Restore from a backup";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(680, 480);
        MinimumSize = new Size(520, 360);
        MinimizeBox = false;
        ShowInTaskbar = false;
        Padding = new Padding(12);

        _grid = Build.Grid()
            .Column("Made", nameof(BackupRow.Made), 160)
            .Column("What it is", nameof(BackupRow.Kind), 200)
            .Column("", nameof(BackupRow.Protected), 90)
            .Remember("Backups");
        _grid.AccessibleName = "Backups, newest first";

        var restore = Build.Button("Restore this one", async (_, _) =>
        {
            if (_grid.Selected<BackupRow>() is { } row)
                await RestoreAsync(row.Backup.Path, $"the backup from {row.Made}");
        });
        _grid.EnableWhen<BackupRow>(_ => true, restore);
        var cancel = Build.Button("Cancel", (_, _) => Close());
        var bottom = Build.Bar(cancel, restore, Build.Button("Choose another file...", OnChooseFile));
        bottom.Dock = DockStyle.Bottom;
        bottom.FlowDirection = FlowDirection.RightToLeft;

        Controls.Add(_grid);
        Controls.Add(_empty);
        Controls.Add(new Label
        {
            Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(640, 0), Padding = new Padding(0, 0, 0, 8),
            Text = "Restoring puts everything back the way it was when the backup was made. What is in WageTracker now is kept as another " +
                "backup, so you can come back to it.",
        });
        Controls.Add(bottom);
        CancelButton = cancel;
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await Ui.RunAsync(this, async () =>
        {
            var rows = (await _backups.ListAsync(_usePreferences)).Select(b => new BackupRow(b, Formats.When(b.Taken))).ToList();
            _grid.Bind(rows);
            _empty.Visible = rows.Count == 0;
        });
    }

    private async void OnChooseFile(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog { Title = "Choose a backup", Filter = "WageTracker backups (*.db;*.wtbackup)|*.db;*.wtbackup" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await RestoreAsync(dialog.FileName, Path.GetFileName(dialog.FileName));
    }

    private async Task RestoreAsync(string path, string description)
    {
        if (!Ui.Confirm(this, $"Replace everything in WageTracker with {description}?\n\nAnything entered since then will no longer be in the app. " +
            "What is there now is kept in the backups folder."))
            return;

        var needsPassword = false;
        if (!await Ui.RunAsync(this, async () => needsPassword = await _backups.NeedsPasswordAsync(path)))
            return;
        if (needsPassword)
        {
            using var form = new PasswordPrompt("Password for the backup",
                "Type the password WageTracker had when the backup was made, or the recovery code from then.",
                password => _backups.RestoreAsync(path, password));
            if (form.ShowDialog(this) != DialogResult.OK)
                return;
        }
        else if (!await Ui.RunAsync(this, () => _backups.RestoreAsync(path)))
            return;

        DialogResult = DialogResult.OK;
        Close();
    }

    private sealed record BackupRow(BackupFileDto Backup, string Made)
    {
        public string Kind => Backup.WasReplaced ? "Replaced by a restored backup" : "Automatic backup";

        public string Protected => Backup.IsProtected ? "Has a password" : "";
    }
}
