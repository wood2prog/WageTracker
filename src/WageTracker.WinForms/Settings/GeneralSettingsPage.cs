using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.Domain.Calendar;
using WageTracker.Domain.Company;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>The pay schedule, payday, overtime, and the company details on reports.</summary>
internal sealed class GeneralSettingsPage : SavedPage
{
    private readonly SettingsService _settings;
    private readonly PreferencesService _preferences;
    private readonly IClock _clock;
    private readonly ComboBox _frequency = Build.DropDown(180);
    private readonly DateTimePicker _anchor = Build.DatePicker();
    private readonly Label _scheduleNote;
    private readonly NumericUpDown _payday = Build.Number(1, PayrollSettings.MaxPayoutDayOfMonth, width: 70);
    private readonly TextBox _overtimeThreshold = new() { Width = 70, TextAlign = HorizontalAlignment.Right };
    private readonly CheckBox _dailyOvertime = new() { Text = "Also after", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly TextBox _dailyThreshold = new() { Width = 70, TextAlign = HorizontalAlignment.Right, AccessibleName = "Hours in a day before overtime" };
    private readonly CheckBox _timeOffCounts = new() { Text = "Paid time off counts toward overtime", AutoSize = true };
    private readonly NumericUpDown _longWeek = Build.Number(1, AppPreferences.MaxLongWeekHours, width: 70);
    private readonly ComboBox _unusedVacation = Build.DropDown(220);
    private readonly TextBox _companyName = new() { Width = 320, MaxLength = CompanyProfile.MaxNameLength };
    private readonly PictureBox _logo = new() { Size = new Size(200, 80), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
    private byte[]? _logoBytes;

    public GeneralSettingsPage(SettingsService settings, PreferencesService preferences, IClock clock)
    {
        _settings = settings;
        _preferences = preferences;
        _clock = clock;

        _frequency.SetChoices([
            new("Every week", PayFrequency.Weekly),
            new("Every two weeks", PayFrequency.BiWeekly),
            new Choice<PayFrequency>("Once a month", PayFrequency.Monthly),
        ]);
        _frequency.SelectedIndexChanged += (_, _) => _anchor.Enabled = _frequency.SelectedValue<PayFrequency>() == PayFrequency.BiWeekly;

        _dailyOvertime.CheckedChanged += (_, _) => _dailyThreshold.Enabled = _dailyOvertime.Checked;

        _unusedVacation.SetChoices([
            new("Is paid out", UnusedVacation.PaidOut),
            new("Carries over to the next year", UnusedVacation.CarriedOver),
            new Choice<UnusedVacation>("Is lost", UnusedVacation.Expires),
        ]);

        Field("Pay people", _frequency);
        Note("Pay periods are whole weeks, Sunday through Saturday. A monthly period holds the weeks whose Sunday " +
            "falls in that month, so it can end a few days into the next month.");
        Field("Two weeks start on", _anchor);
        Note("Only if you pay every two weeks: any Sunday that starts a pay period.");
        _scheduleNote = Note("");
        Field("Payday, day of the month", _payday);
        Note($"1 to {PayrollSettings.MaxPayoutDayOfMonth}. Each pay period is paid on the first payday after it ends.");
        Field("Overtime starts after", Build.Row(_overtimeThreshold, Build.Text("hours in a week")));
        Field("", Build.Row(_dailyOvertime, _dailyThreshold, Build.Text("hours in a day")));
        Note("Only some states require this, such as California. It works for people whose shifts are entered, because a weekly total " +
            "doesn't show the hours in each day. Double time isn't figured.");
        Field("", _timeOffCounts);
        Field("Ask about weeks over", Build.Row(_longWeek, Build.Text("hours")));
        Note("Before a pay period is approved, WageTracker asks whether a longer week is right. This doesn't change anyone's pay.");
        Field("Vacation left at year end", _unusedVacation);
        Note("Someone who leaves is always paid for the vacation they have left. Some states don't allow vacation to be lost, so check " +
            "before you choose that.");
        Note("Changes to payday, overtime, and vacation apply to every pay period that isn't approved yet.");
        Field("Company name", _companyName);
        Field("Logo", Build.Row(_logo, Build.Button("Choose...", OnChooseLogo), Build.Button("Remove", OnRemoveLogo)));
        Note("The name and logo appear at the top of the reports. The logo must be a PNG or JPEG of at most 2 MB.");
        SaveButton(_frequency, _anchor, _payday, _overtimeThreshold, _dailyOvertime, _dailyThreshold, _timeOffCounts, _longWeek, _unusedVacation, _companyName);
    }

    protected override async Task LoadFieldsAsync()
    {
        var (payroll, name, logo) = await _settings.GetGeneralAsync();
        _frequency.Select(payroll.Frequency);
        _anchor.SetDate(payroll.BiWeeklyAnchor ?? WorkWeek.Containing(_clock.Today).Start);
        _anchor.Enabled = payroll.Frequency == PayFrequency.BiWeekly;
        _payday.Value = payroll.PayoutDayOfMonth;
        _overtimeThreshold.Text = Formats.Hours(payroll.OvertimeThresholdHours);
        _dailyOvertime.Checked = _dailyThreshold.Enabled = payroll.DailyOvertimeThresholdHours is not null;
        _dailyThreshold.Text = Formats.Hours(payroll.DailyOvertimeThresholdHours ?? 8m);
        _timeOffCounts.Checked = payroll.TimeOffCountsTowardOvertime;
        _longWeek.Value = (await _preferences.GetAsync()).LongWeekHours;
        _unusedVacation.Select(payroll.UnusedVacation);
        _companyName.Text = name ?? "";
        _scheduleNote.Text = (payroll.ScheduleEffectiveFrom is { } from ? $"The current schedule started {Formats.Date(from)}. " : "")
            + "A change to how often you pay starts the day after the last approved pay period.";
        SetLogo(logo);
    }

    protected override async Task SaveFieldsAsync()
    {
        var frequency = _frequency.SelectedValue<PayFrequency>();
        await _settings.SaveGeneralAsync(new GeneralSettingsInput(
            new ScheduleInput(frequency, frequency == PayFrequency.BiWeekly ? _anchor.ToDateOnly() : null),
            (int)_payday.Value,
            Formats.RequireHours(_overtimeThreshold.Text, "hours before overtime starts"),
            _dailyOvertime.Checked ? Formats.RequireHours(_dailyThreshold.Text, "hours in a day before overtime starts") : null,
            _timeOffCounts.Checked,
            _unusedVacation.SelectedValue<UnusedVacation>(),
            _companyName.Text,
            _logoBytes));
        await _preferences.SaveAsync(await _preferences.GetAsync() with { LongWeekHours = (int)_longWeek.Value });
    }

    private void OnChooseLogo(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog { Title = "Choose a logo", Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        if (new FileInfo(dialog.FileName).Length > CompanyProfile.MaxLogoBytes)
        {
            Ui.ShowWarning(this, "The logo image can be at most 2 MB.");
            return;
        }
        SetLogo(File.ReadAllBytes(dialog.FileName));
        MarkChanged();
    }

    private void OnRemoveLogo(object? sender, EventArgs e)
    {
        SetLogo(null);
        MarkChanged();
    }

    private void SetLogo(byte[]? bytes)
    {
        _logoBytes = bytes;
        var old = _logo.Image;
        _logo.Image = null;
        old?.Dispose();
        if (bytes is null)
            return;
        try
        {
            using var stream = new MemoryStream(bytes);
            using var image = Image.FromStream(stream);
            _logo.Image = new Bitmap(image);
        }
        catch (ArgumentException)
        {
            // Not an image GDI+ can read; saving reports whether it is acceptable.
        }
    }
}
