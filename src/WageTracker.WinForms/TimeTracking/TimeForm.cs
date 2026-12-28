using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.TimeTracking;

/// <summary>A window with one person's shifts, weekly total, and days off. Everything in it saves as it is entered.</summary>
internal sealed class TimeForm : AppForm
{
    private readonly TimeView _view;

    public TimeForm(TimeView view, Guid employeeId, DateOnly date)
    {
        _view = view;
        Text = "Hours and days off";
        Size = new Size(900, 640);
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

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await Ui.RunAsync(this, _view.ReloadAsync);
    }
}
