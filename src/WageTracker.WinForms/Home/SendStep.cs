using WageTracker.Application.Payroll;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Home;

/// <summary>Helps get the report to the accountant, and notes that it was sent.</summary>
internal sealed class SendStep : StepPage
{
    private readonly FlowLayoutPanel _report;
    private readonly Button _sent;
    private readonly Button _mistake;
    private readonly Button _later;
    private readonly Button _nextPeriod;

    public SendStep()
    {
        _report = Build.Bar(
            Build.Button("Open the report", (_, _) => OpenReport?.Invoke()),
            Build.Button("Show it in its folder", (_, _) => ShowInFolder?.Invoke()),
            Build.Button("Start an email", (_, _) => StartEmail?.Invoke()));
        _sent = Build.Primary("I've sent it", (_, _) => Sent?.Invoke());
        _nextPeriod = Build.Primary("Go to the next pay period", (_, _) => NextPeriod?.Invoke());
        _mistake = Build.Button("I found a mistake...", (_, _) => Reopen?.Invoke());
        _later = Build.Button("Send it later", (_, _) => Later?.Invoke());
        Compose([_report], _sent, _nextPeriod, _later, _mistake);
    }

    public event Action? OpenReport;

    public event Action? ShowInFolder;

    public event Action? StartEmail;

    public event Action? Sent;

    public event Action? Later;

    public event Action? Reopen;

    public event Action? NextPeriod;

    public void Show(PayrollPathDto path)
    {
        Explain("Send the report to your accountant",
            "Look it over first, then start an email and attach the report. Windows can't attach it for you, so its folder opens too.\n" +
            "The report has names and pay in it, so send it only to your accountant.");
        ShowButtons(done: false, path.CanReopen);
    }

    public void ShowDone(PayrollRunDto next, bool hasEnded)
    {
        Explain("✓  All done for this pay period",
            $"The report is marked as sent. Next up: {Formats.Period(next.Start, next.End)}" +
            (hasEnded ? ", which is ready for you now." : $", which you can approve from {Formats.LongDay(next.End.AddDays(1))}."));
        ShowButtons(done: true, canReopen: false);
    }

    private void ShowButtons(bool done, bool canReopen)
    {
        _report.Visible = _sent.Visible = _later.Visible = !done;
        _mistake.Visible = !done && canReopen;
        _nextPeriod.Visible = done;
    }
}
