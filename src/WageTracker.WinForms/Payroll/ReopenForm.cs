using WageTracker.Domain.Payroll;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Payroll;

/// <summary>Asks why a finalized pay period is being reopened.</summary>
internal sealed class ReopenForm : DialogForm
{
    private readonly Func<string, Task> _reopen;
    private readonly TextBox _reason = new()
    {
        Width = 360, Height = 70, Multiline = true, MaxLength = PayrollReopening.MaxReasonLength,
    };

    public ReopenForm(DateOnly start, DateOnly end, Func<string, Task> reopen) : base("Reopen pay period")
    {
        _reopen = reopen;
        Field("Pay period", Build.Text(Formats.Range(start, end)));
        Field("Reason", _reason);
        Note("Hours, days off, and pay in this period can be changed again. When you're done, finalize it again and send the " +
            "new report to the payroll accountant. If the period was already paid, tell the accountant about the correction.");
    }

    protected override Task SaveAsync() => _reopen(_reason.Text);
}
