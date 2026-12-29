using System.ComponentModel;
using WageTracker.Application.Employees;
using WageTracker.Application.Payroll;
using WageTracker.Application.Settings;
using WageTracker.Application.TimeTracking;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Employees;
using WageTracker.WinForms.Payroll;
using WageTracker.WinForms.Security;

namespace WageTracker.WinForms.Home;

/// <summary>
/// The home screen: the pay period to work on now and the four steps to finish it. It opens on the step that comes next.
/// </summary>
internal sealed class HomeView : UserControl, IView
{
    private readonly PayrollService _payroll;
    private readonly EmployeeService _employees;

    private readonly SecurityService _security;
    private readonly PreferencesService _preferences;

    private readonly FlowLayoutPanel _offerPassword;
    private readonly Label _period = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly Label _payday = new() { AutoSize = true, Dock = DockStyle.Top, ForeColor = Theme.Muted, Padding = new Padding(2, 0, 0, 6) };
    private readonly FlowLayoutPanel _unsent;
    private readonly Label _unsentText = Build.Text();
    private readonly PathBar _path;
    private readonly HoursStep _hours;
    private readonly CheckStep _check = new();
    private readonly ApproveStep _approve = new();
    private readonly SendStep _send = new();

    private PayrollPathDto? _state;
    private PathStep _step;
    private bool _justSent;
    private DateOnly? _startWith;
    private bool _sendLater;

    public HomeView(PayrollService payroll, EmployeeService employees, TimeEntryService timeEntries, TeamHoursService team,
        SecurityService security, PreferencesService preferences)
    {
        _payroll = payroll;
        _employees = employees;
        _security = security;
        _preferences = preferences;
        Font = new Font("Segoe UI", 10f);
        BackColor = SystemColors.Window;
        Padding = new Padding(20, 12, 20, 14);
        _period.Font = new Font("Segoe UI Semibold", 17f);

        _unsent = Build.Bar(_unsentText, Build.Button("Send it now", async (_, _) => { _sendLater = false; await OpenNextStepAsync(); }));
        _unsent.BackColor = Theme.Question;
        _offerPassword = Build.Bar(
            Build.Text("Anyone who uses this Windows account can open WageTracker and see everyone's pay."),
            Build.Button("Add a password...", OnAddPassword),
            Build.Button("Not now", OnDeclinePassword));
        _offerPassword.BackColor = Theme.Question;
        _offerPassword.Visible = false;
        _path = new PathBar(["Enter hours", "Check and fix", "Approve", "Send to accountant"], async step => await GoAsync((PathStep)step));
        _hours = new HoursStep(timeEntries, team);

        _hours.Next += async () => await GoAsync(PathStep.Check);
        _hours.AddPerson += async () => await AddPersonAsync();
        _hours.Copied += async () => await GoAsync(PathStep.Hours);
        _hours.OtherStart += async () => { _startWith = _state?.OtherStart; await OpenNextStepAsync(); };
        _hours.ShiftsWanted += async (employeeId, week) => await EditTimeAsync(employeeId, week, PathStep.Hours);
        _check.Next += async () => await GoAsync(PathStep.Approve);
        _check.Back += async () => await GoAsync(PathStep.Hours);
        _check.Answered += async (check, isFine) => await AnswerAsync(check, isFine);
        _check.FixWanted += async check => await FixAsync(check);
        _approve.Approve += async () => await ApproveAsync();
        _approve.Next += async () => await GoAsync(PathStep.Send);
        _approve.Back += async () => await GoAsync(PathStep.Check);
        _approve.Reopen += async () => await ReopenAsync();
        _send.OpenReport += async () => await WithReportAsync(Shell.OpenFile);
        _send.ShowInFolder += async () => await WithReportAsync(Shell.ShowInFolder);
        _send.StartEmail += async () => await WithReportAsync(StartEmail);
        _send.Sent += async () => await MarkSentAsync();
        _send.Later += async () => { _sendLater = true; await OpenNextStepAsync(); };
        _send.Reopen += async () => await ReopenAsync();
        _send.NextPeriod += async () => await OpenNextStepAsync();

        var pages = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
        pages.Controls.AddRange([_hours, _check, _approve, _send]);
        foreach (Control page in pages.Controls)
            page.Visible = false;

        // Docked controls are laid out last-added first.
        Controls.AddRange([pages, _path, _payday, _period, _unsent, _offerPassword]);
    }

    /// <summary>The user wants the list of employees.</summary>
    public event Action? PeopleWanted;

    /// <summary>Opens one person's shifts and days off for the week of a date.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public required Func<Guid, DateOnly, Task> OpenTime { get; init; }

    /// <summary>Reloads the period, staying on the open step if it still applies.</summary>
    public async Task ReloadAsync()
    {
        var before = _state?.Run;
        var step = _step;
        _offerPassword.Visible = !_security.IsProtected && !(await _preferences.GetAsync()).PasswordDeclined;
        await LoadAsync();
        await ShowAsync(before is not null && before.Start == _state!.Run.Start && before.IsLocked == _state.Run.IsLocked && CanOpen(step)
            ? step
            : NextStep());
    }

    private void OnAddPassword(object? sender, EventArgs e)
    {
        if (AddPassword.Run(this, _security))
            _offerPassword.Visible = false;
    }

    private async void OnDeclinePassword(object? sender, EventArgs e)
    {
        if (await Ui.RunAsync(this, async () => await _preferences.SaveAsync(await _preferences.GetAsync() with { PasswordDeclined = true })))
            _offerPassword.Visible = false;
    }

    /// <summary>Saves hours that are still being typed.</summary>
    /// <returns>False if they couldn't be saved.</returns>
    public Task<bool> CommitAsync() => _step == PathStep.Hours && _state is not null ? _hours.CommitAsync() : Task.FromResult(true);

    private async Task LoadAsync()
    {
        _justSent = false;
        _state = await _payroll.GetPathAsync(_startWith, _sendLater);
    }

    private Task<bool> OpenNextStepAsync() => Ui.RunAsync(this, async () =>
    {
        await LoadAsync();
        await ShowAsync(NextStep());
    });

    /// <summary>The step to open the period on: the first one with something left to do.</summary>
    private PathStep NextStep() =>
        _state!.Run.IsLocked ? PathStep.Send
        : !_state.HasEnded || _state.Run.Statements.Count == 0
            || _state.Checks.Any(c => c is { Kind: PayrollCheckKind.NoHours, IsAnswered: false }) ? PathStep.Hours
        : PathStep.Check;

    private bool CanOpen(PathStep step) => _state is { } state && !_justSent && step switch
    {
        PathStep.Hours => !state.Run.IsLocked,
        PathStep.Check => !state.Run.IsLocked && state.Run.Statements.Count > 0,
        PathStep.Approve => state.Run.IsLocked || (state.HasEnded && state.ChecksAreDone && state.Run.Statements.Count > 0),
        _ => state.Run.IsLocked,
    };

    /// <summary>Goes to a step with fresh figures, once anything being typed is saved.</summary>
    private Task<bool> GoAsync(PathStep step) => Ui.RunAsync(this, async () =>
    {
        if (!await CommitAsync())
            return;
        await LoadAsync();
        await ShowAsync(CanOpen(step) ? step : NextStep());
    });

    private async Task ShowAsync(PathStep step)
    {
        var state = _state!;
        _step = step;
        _period.Text = Formats.Period(state.Run.Start, state.Run.End);
        _payday.Text = $"Payday is {Formats.LongDay(state.Run.PayoutDate)}";
        _unsent.Visible = state.Unsent is not null;
        if (state.Unsent is { } unsent)
            _unsentText.Text = $"The report for {Formats.Period(unsent.Start, unsent.End)} is approved but not sent yet.";

        switch (step)
        {
            case PathStep.Hours: await _hours.ShowAsync(state); break;
            case PathStep.Check: _check.Show(state); break;
            case PathStep.Approve: _approve.Show(state); break;
            case PathStep.Send: _send.Show(state); break;
        }
        ShowPage();
    }

    private StepState State(PathStep step) =>
        _justSent || step < _step || (step == PathStep.Approve && _state!.Run.IsLocked && _step != step) ? StepState.Done
        : step == _step ? StepState.Now
        : StepState.Ahead;

    private void ShowPage()
    {
        _path.Show(i => State((PathStep)i), i => CanOpen((PathStep)i));
        (Control Page, PathStep Step)[] pages = [(_hours, PathStep.Hours), (_check, PathStep.Check), (_approve, PathStep.Approve), (_send, PathStep.Send)];
        foreach (var (page, step) in pages)
            page.Visible = step == _step;
    }

    private async Task AnswerAsync(PayrollCheckDto check, bool isFine)
    {
        await Ui.RunAsync(this, () => _payroll.AnswerCheckAsync(_state!.Run.Start, check.Key, isFine));
        await GoAsync(PathStep.Check);
    }

    private async Task FixAsync(PayrollCheckDto check)
    {
        var start = _state!.Run.Start;
        switch (check)
        {
            case { Kind: PayrollCheckKind.ZeroPay or PayrollCheckKind.LowOvertimeRate, EmployeeId: { } id }:
                if (await EmployeesView.EditAsync(this, _employees, id, payChangeStart: start))
                    await GoAsync(PathStep.Check);
                break;
            case { Kind: PayrollCheckKind.VacationPayout or PayrollCheckKind.VacationYearEnd, EmployeeId: { } id }:
                await EditTimeAsync(id, start, PathStep.Check);
                break;
            case { EmployeeId: { } id, WeekStart: { } week }:
                if (await GoAsync(PathStep.Hours) && _step == PathStep.Hours)
                    _hours.GoTo(id, week);
                break;
            default:
                PeopleWanted?.Invoke();
                break;
        }
    }

    private async Task EditTimeAsync(Guid employeeId, DateOnly week, PathStep returnTo)
    {
        if (!await CommitAsync())
            return;
        if (await Ui.RunAsync(this, () => OpenTime(employeeId, week)))
            await GoAsync(returnTo);
    }

    private async Task AddPersonAsync()
    {
        if (await CommitAsync() && EmployeesView.Add(this, _employees) is not null)
            await GoAsync(PathStep.Hours);
    }

    private async Task ApproveAsync()
    {
        if (await Ui.RunAsync(this, () => _payroll.FinalizeAsync(_state!.Run.Start)))
        {
            _sendLater = false;
            await OpenNextStepAsync();
        }
    }

    private async Task ReopenAsync()
    {
        var run = _state!.Run;
        using (var form = new ReopenForm(run.Start, run.End, reason => _payroll.ReopenAsync(run.Start, reason)))
            if (form.ShowDialog(this) != DialogResult.OK)
                return;
        await Ui.RunAsync(this, async () =>
        {
            await LoadAsync();
            await ShowAsync(PathStep.Hours);
        });
    }

    private Task<bool> WithReportAsync(Action<string> use) =>
        Ui.RunAsync(this, async () => use(await _payroll.LocateReportAsync(_state!.Run.Start)));

    /// <summary>A mail link can't carry an attachment, so the report's folder opens next to the email.</summary>
    private void StartEmail(string report)
    {
        var run = _state!.Run;
        var period = Formats.Period(run.Start, run.End);
        Shell.ShowInFolder(report);
        Shell.StartEmail($"Payroll for {period}",
            $"Hello,\r\n\r\nThe payroll report for {period} is attached. Payday is {Formats.LongDay(run.PayoutDate)}.\r\n");
    }

    private Task<bool> MarkSentAsync() => Ui.RunAsync(this, async () =>
    {
        await _payroll.SetSentAsync(_state!.Run.Start, sent: true);
        var next = await _payroll.GetPathAsync();
        _justSent = true;
        _send.ShowDone(next.Run, next.HasEnded);
        ShowPage();
    });
}
