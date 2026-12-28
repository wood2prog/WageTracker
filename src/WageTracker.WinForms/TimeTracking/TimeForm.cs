using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.TimeTracking;

/// <summary>A window with one person's shifts, weekly total, and days off. Everything in it saves as it is entered.</summary>
internal sealed class TimeForm : AppForm
{
    private readonly TimeView _view;
    private bool _isDone;

    public TimeForm(TimeView view, Guid employeeId, DateOnly date)
    {
        _view = view;
        Text = "Hours and days off";
        Size = new Size(960, 700);
        MinimumSize = new Size(700, 480);
        MinimizeBox = false;
        ShowInTaskbar = false;
        Padding = new Padding(12);

        var done = Build.Button("Done", (_, _) => Close());
        done.DialogResult = DialogResult.OK;
        var buttons = Build.Bar(done);
        buttons.Dock = DockStyle.Bottom;
        buttons.FlowDirection = FlowDirection.RightToLeft;
        view.Dock = DockStyle.Fill;
        view.StartWith(employeeId, date);
        Controls.Add(view);
        Controls.Add(buttons);
        CancelButton = done;
    }

    /// <summary>Saves what is still being typed. If it can't be saved, the user can go back to it.</summary>
    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || _isDone)
            return;
        var commit = _view.CommitAsync();
        if (e.CloseReason == CloseReason.ApplicationExitCall)
            return; // closed from the lock screen, where staying open isn't possible
        if (commit.IsCompleted)
        {
            e.Cancel = !await commit;
            return;
        }
        e.Cancel = true;
        if (_isDone = await commit)
            Close();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await Ui.RunAsync(this, _view.ReloadAsync);
    }
}
