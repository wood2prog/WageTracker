using WageTracker.Application.Abstractions;
using WageTracker.Application.Payroll;
using WageTracker.Application.Reports;
using WageTracker.Domain.Employees;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Home;

namespace WageTracker.WinForms.Payroll;

/// <summary>
/// One pay period's payroll: a live preview while the period is open, or the stored statements once it is approved.
/// Approving (finalizing, in the code) locks the period and writes the report for the accountant; other reports are picked
/// from a list.
/// </summary>
internal sealed class PayrollView : UserControl, IView
{
    private readonly PayrollService _payroll;
    private readonly ReportService _reports;
    private readonly IClock _clock;

    private readonly DateTimePicker _periodOf = Build.DatePicker();
    private readonly Label _period = Build.Text(bold: true);
    private readonly Label _status = Build.Text();
    private readonly Label _total = Build.Text(bold: true);
    private const int MaxWarningsShown = 12;

    private readonly Button _approve;
    private readonly Button _reopen;
    private readonly Button _sent;
    private readonly ComboBox _report = Build.DropDown(220);
    private readonly Button _createReport;
    private readonly DataGridView _statements;
    private readonly DataGridView _weeks;
    private readonly GroupBox _weeksGroup;
    private readonly Label _math = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 6) };

    private DateOnly _date;
    private PayrollRunDto? _run;
    private bool _loading;
    private bool _opened;

    public PayrollView(PayrollService payroll, ReportService reports, IClock clock)
    {
        _payroll = payroll;
        _reports = reports;
        _clock = clock;
        _date = clock.Today;

        _periodOf.SetDate(_date);
        _periodOf.ValueChanged += async (_, _) => { if (!_loading) await ShowPeriodAsync(_periodOf.ToDateOnly()); };

        _approve = Build.Button("Approve and make the report...", OnApprove);
        _reopen = Build.Button("Reopen to make a change...", OnReopen);
        _sent = Build.Button("Mark as sent", OnSent);
        _report.SetChoices(reports.List().Select(r => new Choice<ReportDto>(r.Name, r)));
        if (_report.Items.Count > 0)
            _report.SelectedIndex = 0;
        _report.SelectedIndexChanged += (_, _) => EnableCreateReport();
        _createReport = Build.Button("Create report", OnCreateReport);

        _statements = Build.Grid()
            .Column("Person", nameof(StatementRow.Employee), 150)
            .Column("Rate", nameof(StatementRow.Rate), 80, right: true)
            .Column("Worked", nameof(StatementRow.Worked), 65, right: true)
            .Column("Time off", nameof(StatementRow.TimeOff), 65, right: true)
            .Column("Overtime", nameof(StatementRow.OvertimeHours), 75, right: true)
            .Column("Regular pay", nameof(StatementRow.BasePay), 90, right: true)
            .Column("Overtime pay", nameof(StatementRow.OvertimePay), 90, right: true)
            .Column("Overtime paid next time", nameof(StatementRow.Deferred), 105, right: true)
            .Column("Unused vacation", nameof(StatementRow.VacationPayout), 95, right: true)
            .Column("Pay before taxes", nameof(StatementRow.Gross), 95, right: true)
            .Remember("Past pay periods, people");
        _statements.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _statements.SelectionChanged += (_, _) => ShowWeeks();

        _weeks = Build.Grid()
            .Column("Week", nameof(WeekRow.Week), 180)
            .Column("Worked", nameof(WeekRow.Worked), 80, right: true)
            .Column("Time off", nameof(WeekRow.TimeOff), 80, right: true)
            .Column("Regular", nameof(WeekRow.Regular), 80, right: true)
            .Column("Overtime", nameof(WeekRow.Overtime), 80, right: true)
            .Remember("Past pay periods, weeks");
        _weeksGroup = Build.Group("Weeks", _math, _weeks);

        var totals = Build.Bar(_total);
        totals.Dock = DockStyle.Bottom;
        _math.AccessibleName = "How this person's pay was worked out";
        var split = Build.Split("Past pay periods", Build.Group("Everyone's pay", totals, _statements), _weeksGroup, topShare: 0.6);

        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        header.Controls.Add(Build.Bar(
            Build.Text("Pay period with"), _periodOf,
            Build.Button("◀ Previous period", async (_, _) => await ShowPeriodAsync((_run?.Start ?? _date).AddDays(-1))),
            Build.Button("Current period", async (_, _) => await ShowPeriodAsync(_clock.Today)),
            Build.Button("Next period ▶", async (_, _) => await ShowPeriodAsync((_run?.End ?? _date).AddDays(1)))));
        header.Controls.Add(_period);
        header.Controls.Add(_status);
        header.Controls.Add(Build.Bar(_approve, _reopen, _sent, Build.Text("Report"), _report, _createReport));

        Controls.Add(split);
        Controls.Add(header);
    }

    public async Task ReloadAsync()
    {
        if (!_opened)
        {
            _opened = true;
            _date = await _payroll.LatestFinalizedAsync() ?? _date;
            _loading = true;
            _periodOf.SetDate(_date);
            _loading = false;
        }
        var selectedId = _statements.Selected<StatementRow>()?.Statement.EmployeeId;
        var today = _clock.Today;
        _run = await _payroll.GetRunAsync(_date);

        _period.Text = $"{Formats.Range(_run.Start, _run.End)}   ·   {_run.WeekCount} week{(_run.WeekCount == 1 ? "" : "s")}" +
            $"   ·   Payday {Formats.Date(_run.PayoutDate)}";
        _status.Text = _run.IsLocked
            ? (_run.LockedAt is { } approvedAt ? $"Approved {Formats.When(approvedAt)}. " : "Approved. ") + "Nothing in this pay period can change unless you reopen it. " +
                (_run.SentAt is { } sentAt ? $"Sent to the accountant {Formats.ShortDate(DateOnly.FromDateTime(sentAt))}." : "Not sent to the accountant yet.")
            : today <= _run.End ? $"Not approved yet. These are the figures so far. You can approve this pay period from {Formats.LongDay(_run.End.AddDays(1))}."
            : "Not approved yet. These figures come from the hours and days off entered so far.";
        _status.ForeColor = _run.IsLocked ? Theme.Done : Theme.Text;
        _approve.Enabled = !_run.IsLocked && _run.End < today;
        _reopen.Enabled = _sent.Enabled = _run.IsLocked;
        _sent.Text = _run.SentAt is null ? "Mark as sent" : "Mark as not sent";
        EnableCreateReport();
        _total.Text = $"Total before taxes: {Formats.Money(_run.TotalGrossPay)}   ·   {_run.Statements.Count} {(_run.Statements.Count == 1 ? "person" : "people")}";

        _statements.Bind(_run.Statements.Select(StatementRow.From).ToList(), r => r.Statement.EmployeeId == selectedId);
        ShowWeeks();
    }

    private async Task ShowPeriodAsync(DateOnly date)
    {
        _date = date;
        _loading = true;
        _periodOf.SetDate(date);
        _loading = false;
        await Ui.RunAsync(this, ReloadAsync);
    }

    private void ShowWeeks()
    {
        var statement = _statements.Selected<StatementRow>()?.Statement;
        _weeksGroup.Text = statement is null ? "Weeks" : $"Weeks for {statement.EmployeeName}";
        _math.Text = statement is null ? "" : PayMath.Explain(statement);
        _weeks.Bind(statement?.Weeks.Select(WeekRow.From).ToList() ?? []);
    }

    private async void OnApprove(object? sender, EventArgs e)
    {
        if (_run is not { } run)
            return;
        List<string> warnings = [];
        if (!await Ui.RunAsync(this, async () => warnings =
                (await _payroll.CheckAsync(run.Start)).Where(c => !c.IsAnswered).Select(c => c.Message).ToList()))
            return;
        if (!Ui.Confirm(this,
                $"Approve the pay period {Formats.Range(run.Start, run.End)}?\n\n" + CheckFirst(warnings) +
                "This locks these hours and makes the report for your accountant. If you spot a mistake afterward, you can reopen " +
                "this pay period until the next one is approved."))
            return;

        FinalizeResult? result = null;
        var approved = await Ui.RunAsync(this, async () => result = await _payroll.FinalizeAsync(run.Start));
        await Ui.RunAsync(this, ReloadAsync);
        if (approved)
            OfferToOpen(result!.ReportLocation);
    }

    private static string CheckFirst(IReadOnlyList<string> warnings)
    {
        if (warnings.Count == 0)
            return "";
        var shown = string.Join("\n", warnings.Take(MaxWarningsShown).Select(w => $"•  {w}"));
        var more = warnings.Count > MaxWarningsShown ? $"\n•  And {warnings.Count - MaxWarningsShown} more." : "";
        return $"Check these first:\n{shown}{more}\n\n";
    }

    private async void OnReopen(object? sender, EventArgs e)
    {
        if (_run is not { } run)
            return;
        using var form = new ReopenForm(run.Start, run.End, reason => _payroll.ReopenAsync(run.Start, reason));
        if (form.ShowDialog(this) == DialogResult.OK)
            await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnSent(object? sender, EventArgs e)
    {
        if (_run is not { } run)
            return;
        await Ui.RunAsync(this, async () =>
        {
            await _payroll.SetSentAsync(run.Start, run.SentAt is null);
            await ReloadAsync();
        });
    }

    /// <summary>Reports that show stored statements can only be created once the period is approved.</summary>
    private void EnableCreateReport() =>
        _createReport.Enabled = _run is { } run && _report.SelectedValue<ReportDto>() is { } report
            && (run.IsLocked || !report.RequiresFinalizedPeriod);

    private async void OnCreateReport(object? sender, EventArgs e)
    {
        if (_run is not { } run || _report.SelectedValue<ReportDto>() is not { } report)
            return;
        string? location = null;
        if (await Ui.RunAsync(this, async () => location = await _reports.CreateAsync(report.Name, run.Start)))
            OfferToOpen(location!);
    }

    private void OfferToOpen(string reportPath)
    {
        if (Ui.AskYesNo(this, $"The report was saved to:\n{reportPath}\n\nOpen it now?"))
        {
            try
            {
                Shell.OpenFile(reportPath);
            }
            catch (Exception ex)
            {
                Ui.ShowError(this, ex);
            }
        }
    }

    private sealed record StatementRow(
        PayStatementDto Statement, string Employee, string Rate, string Worked, string TimeOff, string OvertimeHours,
        string BasePay, string OvertimePay, string Deferred, string VacationPayout, string Gross)
    {
        public static StatementRow From(PayStatementDto s) => new(
            s,
            s.EmployeeName,
            s.CompensationType == CompensationType.Hourly ? $"{Formats.Money(s.HourlyRate)} an hour" : "Salary",
            Formats.Hours(s.WorkedHours),
            Formats.Hours(s.TimeOffHours),
            Formats.Hours(s.OvertimeHours),
            Formats.Money(s.BasePay),
            Formats.Money(s.OvertimePay),
            s.DeferredOvertimePay == 0 ? "" : Formats.Money(s.DeferredOvertimePay),
            s.VacationPayout == 0 ? "" : $"{Formats.Money(s.VacationPayout)} ({s.VacationDaysPaidOut} {(s.VacationDaysPaidOut == 1 ? "day" : "days")})",
            Formats.Money(s.GrossPay));
    }

    private sealed record WeekRow(string Week, string Worked, string TimeOff, string Regular, string Overtime)
    {
        public static WeekRow From(WeekDto w) => new(
            Formats.Range(w.Start, w.End),
            Formats.Hours(w.WorkedHours),
            Formats.Hours(w.TimeOffHours),
            Formats.Hours(w.RegularHours),
            Formats.Hours(w.OvertimeHours));
    }
}
