using WageTracker.Application.Employees;
using WageTracker.Domain.Employees;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Employees;

/// <summary>Adds or edits an employee.</summary>
internal sealed class EmployeeForm : DialogForm
{
    private const string UsualOvertime = "Time and a half is the usual rate.";
    private const string LowOvertime =
        "This is less than time and a half, which is usually the least the law allows for overtime. Check before you use it.";

    private readonly Func<EmployeeInput, Task> _save;
    private readonly TextBox _firstName = new() { Width = 220 };
    private readonly TextBox _lastName = new() { Width = 220 };
    private readonly OptionalDatePicker _birthDate = new();
    private readonly OptionalDatePicker _hireDate = new();
    private readonly OptionalDatePicker _endDate = new();
    private readonly ComboBox _employmentType = Build.DropDown(140);
    private readonly ComboBox _compensationType = Build.DropDown(140);
    private readonly NumericUpDown _amount = Build.Number(0, 100_000_000, places: 2, width: 140);
    private readonly Label _amountUnit = Build.Text();
    private readonly CheckBox _overtimeEligible = new() { Text = "Gets paid extra for overtime", AutoSize = true };
    private readonly ComboBox _overtimeRate = Build.DropDown(180);
    private readonly Label _overtimeNote;
    private readonly NumericUpDown _vacationDays = Build.Number(0, 366);
    private readonly ComboBox _timeRecording = Build.DropDown(220);
    private readonly ComboBox _payStarts = Build.DropDown(260);

    /// <param name="existing">The employee to edit, or null to add one.</param>
    /// <param name="payStarts">When a pay change can start. Needed only to edit.</param>
    /// <param name="payChangeStart">The pay period start to suggest for a pay change, or null for the usual one.</param>
    /// <param name="save">Saves the input through the employee service.</param>
    public EmployeeForm(EmployeeDto? existing, PayStartsDto? payStarts, Func<EmployeeInput, Task> save,
        DateOnly? payChangeStart = null)
        : base(existing is null ? "Add employee" : $"Edit {existing.FullName}")
    {
        _save = save;

        _employmentType.SetChoices([new("Full-time", EmploymentType.FullTime), new Choice<EmploymentType>("Part-time", EmploymentType.PartTime)]);
        _compensationType.SetChoices([new("Hourly", CompensationType.Hourly), new Choice<CompensationType>("Salary", CompensationType.Salary)]);
        _compensationType.SelectedIndexChanged += (_, _) => ShowCompensationType();
        _timeRecording.SetChoices([
            new("Shifts (start and end times)", TimeRecording.Daily),
            new Choice<TimeRecording>("One total for each week", TimeRecording.Weekly)]);

        Field("First name", _firstName);
        Field("Last name", _lastName);
        Field("First day", _hireDate);
        Note("The first day they worked for you. Hours before it can't be entered.");
        Field("Last day", _endDate);
        Note("Leave this blank while they still work for you.");
        Field("Birth date", _birthDate);
        Note("Optional. It isn't used to figure pay.");
        Field("Employment", _employmentType);
        Note("Only full-time people get holidays, vacation, and other paid time off.");
        Field("Pay type", _compensationType);
        Field("Pay", Build.Row(_amount, _amountUnit));
        Field("", _overtimeEligible);
        Field("Overtime pays", _overtimeRate);
        _overtimeNote = Note(UsualOvertime);
        _overtimeRate.SelectedIndexChanged += (_, _) => WarnOfLowOvertime();
        _overtimeEligible.CheckedChanged += (_, _) => WarnOfLowOvertime();
        if (payStarts is not null)
        {
            _payStarts.SetChoices(payStarts.Starts.Select(s => new Choice<DateOnly>(
                s == payStarts.Default ? $"{Formats.ShortDate(s)} (this pay period)"
                : s > payStarts.Default ? $"{Formats.ShortDate(s)} (next pay period)"
                : s == existing?.HireDate ? $"{Formats.ShortDate(s)} (since hired)"
                : Formats.ShortDate(s), s)));
            _payStarts.Select(payChangeStart is { } start && payStarts.Starts.Contains(start) ? start : payStarts.Default);
            Field("Pay changes start", _payStarts);
            Note("If you change the employment, pay, or overtime above, the change applies from this day on. " +
                "Hours worked before it keep the old pay.");
        }
        Field("Vacation days per year", _vacationDays);
        Field("Enter hours", _timeRecording);
        Note("Choose one total if you already have it, such as from a timesheet.");

        if (existing is null)
        {
            _employmentType.Select(EmploymentType.FullTime);
            _compensationType.Select(CompensationType.Hourly);
            SetOvertimeRates(50);
            _vacationDays.Value = 10;
            _timeRecording.Select(TimeRecording.Daily);
        }
        else
        {
            _firstName.Text = existing.FirstName;
            _lastName.Text = existing.LastName;
            _birthDate.Date = existing.BirthDate;
            _hireDate.Date = existing.HireDate;
            _endDate.Date = existing.EndDate;
            _employmentType.Select(existing.EmploymentType);
            _compensationType.Select(existing.CompensationType);
            _amount.Value = existing.CompensationAmount;
            _overtimeEligible.Checked = existing.OvertimeEligible;
            SetOvertimeRates(existing.OvertimePercentage);
            _vacationDays.Value = existing.VacationDaysPermitted;
            _timeRecording.Select(existing.TimeRecording);
        }
        ShowCompensationType();
    }

    protected override Task SaveAsync() => _save(new EmployeeInput(
        _firstName.Text,
        _lastName.Text,
        _birthDate.Date,
        _hireDate.Date ?? throw new InputException("Choose the first day they worked for you."),
        _endDate.Date,
        _employmentType.SelectedValue<EmploymentType>(),
        _compensationType.SelectedValue<CompensationType>(),
        _amount.Value,
        _overtimeEligible.Checked,
        _overtimeRate.SelectedValue<decimal>(),
        (int)_vacationDays.Value,
        _timeRecording.SelectedValue<TimeRecording>(),
        _payStarts.Items.Count > 0 ? _payStarts.SelectedValue<DateOnly>() : null));

    /// <summary>The usual overtime rates, and the person's own if it is another one.</summary>
    private void SetOvertimeRates(decimal current)
    {
        _overtimeRate.SetChoices(new[] { 0m, 50m, 100m, current }.Distinct().Order()
            .Select(p => new Choice<decimal>(p == 0 ? "The regular rate" : Formats.OvertimeRate(p), p)));
        _overtimeRate.Select(current);
    }

    /// <summary>The note stays in place and changes, since hiding it would move the fields after it.</summary>
    private void WarnOfLowOvertime()
    {
        var isLow = _overtimeEligible.Checked && _overtimeRate.SelectedItem is not null
            && _overtimeRate.SelectedValue<decimal>() < PayTerms.UsualLeastOvertimePercentage;
        _overtimeNote.Text = isLow ? LowOvertime : UsualOvertime;
        _overtimeNote.ForeColor = isLow ? Theme.Text : SystemColors.GrayText;
        _overtimeNote.BackColor = isLow ? Theme.Question : Color.Empty;
    }

    /// <summary>Hourly employees always earn overtime; salaried employees only when marked eligible.</summary>
    private void ShowCompensationType()
    {
        var hourly = _compensationType.SelectedValue<CompensationType>() == CompensationType.Hourly;
        _amountUnit.Text = hourly ? "per hour" : "per year";
        _overtimeEligible.Enabled = !hourly;
        if (hourly)
            _overtimeEligible.Checked = true;
        WarnOfLowOvertime();
    }
}
