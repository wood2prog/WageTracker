using WageTracker.Application.Payroll;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Home;

/// <summary>Asks for the go-ahead, or, once the period is approved, offers to reopen it.</summary>
internal sealed class ApproveStep : StepPage
{
    private readonly Button _approve;
    private readonly Button _send;
    private readonly Button _back;
    private readonly Button _reopen;

    public ApproveStep()
    {
        _approve = Build.Primary("Approve and make the report", (_, _) => Approve?.Invoke());
        _send = Build.Primary("Next: send", (_, _) => Next?.Invoke());
        _back = Build.Button("Go back and change something", (_, _) => Back?.Invoke());
        _reopen = Build.Button("Reopen to make a change...", (_, _) => Reopen?.Invoke());
        Compose([], _approve, _send, _back, _reopen);
    }

    public event Action? Approve;

    public event Action? Next;

    public event Action? Back;

    public event Action? Reopen;

    public void Show(PayrollPathDto path)
    {
        var (run, people) = (path.Run, path.Run.Statements.Count);
        if (run.IsLocked)
            Explain("Approved", $"{Formats.Money(run.TotalGrossPay)} before taxes for {people} {(people == 1 ? "person" : "people")}. " +
                "These hours are locked and the report is ready to send." +
                (path.CanReopen ? "" : " A later pay period builds on this one, or the pay schedule changed, so it can't be reopened."));
        else
            Explain($"Ready to approve {Formats.Money(run.TotalGrossPay)} for {people} {(people == 1 ? "person" : "people")}?",
                "Approving locks these hours and makes the report for your accountant. If you spot a mistake afterward, you can reopen " +
                "this pay period until the next one is approved.");
        _approve.Visible = _back.Visible = !run.IsLocked;
        _send.Visible = run.IsLocked;
        _reopen.Visible = run.IsLocked && path.CanReopen;
    }
}
