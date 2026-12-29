using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using WageTracker.Application;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Employees;
using WageTracker.Application.Payroll;
using WageTracker.Application.Settings;
using WageTracker.Application.TimeTracking;
using WageTracker.Domain.Calendar;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Infrastructure;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Settings;
using WageTracker.WinForms.Setup;
using WinFormsApp = System.Windows.Forms.Application;

namespace WageTracker.WinForms.Tests;

/// <summary>
/// Opens the real forms against a temp database and clicks through them, pumping messages so the async loads run.
/// Message boxes are recorded instead of shown; any recorded message is a failure unless the test expects it.
/// </summary>
public sealed class SmokeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "WageTrackerUiTests", Guid.NewGuid().ToString("N"));
    private readonly List<string> _messages = [];

    /// <summary>Questions a test expects to be asked, which don't count as problems.</summary>
    private Func<string, bool> _expected = _ => false;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void First_time_setup_asks_four_things_and_saves_them()
    {
        using var services = BuildServices();

        RunSta(() =>
        {
            using var form = services.GetRequiredService<SetupForm>();
            form.Show();

            var schedule = Page<ScheduleStep>(form);
            PumpUntil(() => schedule.Visible);
            Find<RadioButton>(schedule, b => b.Text == "Every two weeks").Checked = true;
            Find<ComboBox>(schedule).SelectedIndex = 1;
            Click(schedule, "Next");

            var payday = Page<PaydayStep>(form);
            PumpUntil(() => payday.Visible);
            Find<NumericUpDown>(payday).Value = 15;
            Click(payday, "Back"); // answers are kept
            PumpUntil(() => schedule.Visible);
            Click(schedule, "Next");
            Click(payday, "Next");

            var holidays = Page<HolidaysStep>(form);
            PumpUntil(() => holidays.Visible);
            var list = Find<CheckedListBox>(holidays);
            list.SetItemChecked(0, false); // New Year's Day
            Assert.False(Wait(services.GetRequiredService<SettingsService>().IsConfiguredAsync));
            Click(holidays, "Next");

            var people = Page<PeopleStep>(form);
            PumpUntil(() => people.Visible);
            Assert.False(HasButton(people, "Start using WageTracker"));

            WithDialog("Settings", dialog =>
            {
                Assert.Equal(["General", "Time-off types", "Holidays", "Backups", "Security"], Find<TabControl>(dialog).TabPages.Cast<TabPage>().Select(p => p.Text));
                PumpUntil(() => Find<NumericUpDown>(dialog).Value == 15);
                dialog.Close();
            }, () => Click(people, "More options..."));

            WithDialog("Add employee", dialog =>
            {
                FillInPerson(dialog);
                Click(dialog, "OK");
            }, () => Click(people, "Add a person..."));
            PumpUntil(() => HasButton(people, "Start using WageTracker"));
            Assert.Equal("Ada Lovelace", Assert.Single(Find<ListBox>(people).Items.Cast<string>()));

            Click(people, "Start using WageTracker");
            PumpUntil(() => !form.Visible);
            Assert.Empty(_messages);
        });

        var saved = Wait(services.GetRequiredService<SettingsService>().GetAsync);
        Assert.Equal(PayFrequency.BiWeekly, saved.Frequency);
        Assert.Equal(LastWeek.Start, saved.BiWeeklyAnchor);
        Assert.Equal(15, saved.PayoutDayOfMonth);
        Assert.Equal(40m, saved.OvertimeThresholdHours);
        Assert.Equal(["Memorial Day", "Independence Day", "Labor Day", "Thanksgiving", "Christmas Day"], saved.Holidays.Select(h => h.Name));
    }

    [Fact]
    public void Closing_setup_early_asks_first_and_saves_nothing()
    {
        using var services = BuildServices();

        RunSta(() =>
        {
            using var form = services.GetRequiredService<SetupForm>();
            form.Show();
            PumpUntil(() => form.Visible);
            _expected = text => text.StartsWith("Setup isn't finished");
            form.Close();
            Assert.Single(_messages);
            Assert.False(form.Visible);
        });

        Assert.False(Wait(services.GetRequiredService<SettingsService>().IsConfiguredAsync));
    }

    [Fact]
    public void The_main_window_shows_people_their_time_and_past_periods()
    {
        using var services = BuildServices();
        var lastMonday = LastWeek.Start.AddDays(1).ToDateTime(new TimeOnly(8, 0));
        var ada = AddPerson(services);
        Wait(() => services.GetRequiredService<TimeEntryService>().RecordAsync(ada, lastMonday, lastMonday.AddHours(8)));

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();

            var people = Open<Employees.EmployeesView>(form, "People");
            PumpUntil(() => Grids(people)[0].Rows.Count == 1);

            WithDialog("Hours and days off", dialog =>
            {
                PumpUntil(() => Find<ComboBox>(dialog).SelectedItem is not null);
                Find<Button>(dialog, b => b.Text.Contains("Previous week")).PerformClick();
                PumpUntil(() => (string?)Grids(dialog)[0].Rows[1].Cells[4].Value == "8.00");
                Find<Button>(dialog, b => b.Text == "Done").PerformClick();
            }, () => Click(people, "Hours and days off..."));

            var past = Open<Payroll.PayrollView>(form, "Past pay periods");
            PumpUntil(() => Grids(past)[0].Rows.Count == 1);
            Assert.False(Find<Button>(past, b => b.Text.StartsWith("Approve")).Enabled); // this week isn't over
            Click(past, "Previous period");
            PumpUntil(() => (string?)Grids(past)[0].Rows[0].Cells[2].Value == "8.00");

            var menu = form.MainMenuStrip!.Items[0] as ToolStripMenuItem;
            WithDialog("Change history", dialog =>
            {
                PumpUntil(() => Grids(dialog)[0].Rows.Count > 0);
                Assert.Equal("Shift", Grids(dialog)[0].Rows[0].Cells[3].Value);
                Click(dialog, "Close");
            }, () => menu!.DropDownItems.Cast<ToolStripItem>().First(i => i.Text == "Change &history...").PerformClick());

            form.Close();
        });
    }

    [Fact]
    public void Weekly_hours_are_entered_as_one_total_for_one_person()
    {
        using var services = BuildServices();
        var ada = AddPerson(services, TimeRecording.Weekly);

        RunSta(() =>
        {
            using var form = new TimeTracking.TimeForm(ActivatorUtilities.CreateInstance<TimeTracking.TimeView>(services), ada, LastWeek.Start);
            form.Show();
            PumpUntil(() => Find<Label>(form, l => l.Text.StartsWith("Not entered yet")).Visible);

            Assert.False(Grids(form)[0].Visible);
            Find<TextBox>(form).Text = "41:30";
            Click(form, "Save hours");
            PumpUntil(() => Descendants(form).OfType<Label>().Any(l => l.Text.Contains("Worked 41.50 hours")));

            form.Close();
        });

        Assert.Equal(41.5m, WeeklyHours(services, ada));
    }

    [Fact]
    public void Shifts_are_typed_into_the_week_and_saved_on_leaving_the_row()
    {
        using var services = BuildServices();
        var ada = AddPerson(services);

        RunSta(() =>
        {
            using var form = new TimeTracking.TimeForm(ActivatorUtilities.CreateInstance<TimeTracking.TimeView>(services), ada, LastWeek.Start);
            form.Show();
            var grid = Grids(form)[0];
            PumpUntil(() => grid.Rows.Count == 7);
            Assert.Equal(1, grid.CurrentCell!.RowIndex); // Monday

            TypeInto(grid, 1, 1, "8");
            TypeInto(grid, 1, 2, "4:30");
            TypeInto(grid, 1, 3, "30");
            grid.CurrentCell = grid.Rows[2].Cells[1];
            PumpUntil(() => Descendants(form).OfType<Label>().Any(l => l.Text.Contains("Worked 8.00 hours")));
            Assert.Equal("4:30 PM", grid.Rows[1].Cells[2].Value);

            // A shift that makes no sense keeps what was typed, and closing asks about it.
            _expected = text => text.StartsWith("Enter when the shift") || text.StartsWith("A shift you typed");
            TypeInto(grid, 2, 1, "8");
            grid.CurrentCell = grid.Rows[3].Cells[1];
            PumpUntil(() => (string?)grid.Rows[2].Cells[5].Value == "Not saved");
            form.Close();
            PumpUntil(() => _messages.Count >= 3);
            Assert.True(form.Visible);

            TypeInto(grid, 2, 2, "12");
            form.Close();
            PumpUntil(() => !form.Visible);
        });

        var shifts = Wait(() => services.GetRequiredService<TimeEntryService>().ListAsync(ada, LastWeek.Start, LastWeek.End));
        Assert.Equal([8m, 4m], shifts.Select(s => s.Hours));
        Assert.Equal(30, shifts[0].BreakMinutes);
    }

    [Fact]
    public void Last_weeks_hours_can_be_copied_for_the_whole_team()
    {
        using var services = BuildServices();
        var ada = AddPerson(services, TimeRecording.Weekly);
        var before = LastWeek.Previous().Start;
        Wait(() => services.GetRequiredService<TimeEntryService>().SetWeeklyHoursAsync(ada, before, 38m));
        Wait(() => services.GetRequiredService<PayrollService>().FinalizeAsync(before));
        Wait(async () => { await services.GetRequiredService<PayrollService>().SetSentAsync(before, true); return true; });

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            var hours = Page<Home.HoursStep>(form);
            PumpUntil(() => hours.Visible && Grids(hours)[0].Rows.Count == 1);
            _expected = text => text.StartsWith("Copy hours from");
            Click(hours, "Copy last week...");
            PumpUntil(() => (string?)Grids(hours)[0].Rows[0].Cells[1].Value == "38.00");
            form.Close();
        });

        Assert.Equal(38m, WeeklyHours(services, ada));
    }

    [Fact]
    public void The_guided_path_goes_from_hours_to_a_sent_report()
    {
        using var services = BuildServices();
        var ada = AddPerson(services, TimeRecording.Weekly);
        var started = new List<string>();

        RunSta(() =>
        {
            var start = Shell.Start;
            Shell.Start = info => started.Add($"{info.FileName} {info.Arguments}".Trim());
            try
            {
                using var form = services.GetRequiredService<MainForm>();
                form.Show();

                // Missing hours are asked about, and Fix hours goes back to them.
                var hours = Page<Home.HoursStep>(form);
                PumpUntil(() => hours.Visible && Grids(hours)[0].Rows.Count == 1);
                Click(hours, "Next: check the numbers");
                var check = Page<Home.CheckStep>(form);
                PumpUntil(() => check.Visible);
                var next = Find<Button>(check, b => b.Text == "Next: approve");
                Assert.False(next.Enabled);
                Click(check, "Fix hours");
                PumpUntil(() => hours.Visible);

                // What is still being typed is saved on the way to the next step.
                Type(hours, "75");
                Click(hours, "Next: check the numbers");
                PumpUntil(() => check.Visible);
                Assert.Equal(75m, WeeklyHours(services, ada));
                Assert.Contains("35 hours of overtime at", (string)Grids(check)[0].Rows[0].Cells[1].Value!);

                Click(check, "It's right");
                PumpUntil(() => !HasButton(check, "It's right"));
                Click(check, "That's right");
                while (!next.Enabled) // the period may hold December 31, which adds a vacation payout to check
                {
                    PumpUntil(() => next.Enabled || HasButton(check, "It's right"));
                    if (!next.Enabled)
                        Click(check, "It's right");
                }
                next.PerformClick();
                var approve = Page<Home.ApproveStep>(form);
                PumpUntil(() => approve.Visible);
                Click(approve, "Approve and make the report");

                var send = Page<Home.SendStep>(form);
                PumpUntil(() => send.Visible);
                Click(send, "Open the report");
                Click(send, "Start an email");
                PumpUntil(() => started.Count == 3);
                Assert.True(File.Exists(started[0]));
                Assert.StartsWith("explorer.exe /select,", started[1]);
                Assert.StartsWith("mailto:?subject=Payroll%20for%20", started[2]);

                Click(send, "I've sent it");
                PumpUntil(() => HasButton(send, "Go to the next pay period"));
                Click(send, "Go to the next pay period");
                PumpUntil(() => hours.Visible);
                form.Close();
            }
            finally
            {
                Shell.Start = start;
            }
        });

        Assert.NotNull(Wait(() => services.GetRequiredService<PayrollService>().GetRunAsync(LastWeek.Start)).SentAt);
    }

    [Fact]
    public void About_shows_the_version()
    {
        using var services = BuildServices();
        AddPerson(services);

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            var about = form.MainMenuStrip!.Items.Cast<ToolStripItem>().Single(i => i.Text == "&About");
            WithDialog("About WageTracker", dialog =>
            {
                Assert.Matches(@"^Version \d+\.\d+\.\d+$", Find<Label>(dialog, l => l.Text.StartsWith("Version")).Text);
                Click(dialog, "Close");
            }, about.PerformClick);
            form.Close();
        });
    }

    [Fact]
    public void Hours_that_make_no_sense_are_refused_and_put_back()
    {
        using var services = BuildServices();
        var ada = AddPerson(services, TimeRecording.Weekly);

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            var hours = Page<Home.HoursStep>(form);
            PumpUntil(() => hours.Visible && Grids(hours)[0].Rows.Count == 1);

            _expected = text => text.StartsWith("Enter the hours for Ada Lovelace");
            Type(hours, "lots");
            Click(hours, "Next: check the numbers");
            PumpUntil(() => _messages.Count == 1);
            Assert.True(hours.Visible);
            Assert.Equal("", Grids(hours)[0].Rows[0].Cells[1].Value);

            // Closing the window saves what is being typed.
            Type(hours, "12:30");
            form.Close();
        });

        Assert.Equal(12.5m, WeeklyHours(services, ada));
    }

    [Fact]
    public void A_first_time_user_is_asked_to_add_people()
    {
        using var services = BuildServices();
        Wait(() => services.GetRequiredService<SettingsService>().InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 10));

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            var hours = Page<Home.HoursStep>(form);
            PumpUntil(() => hours.Visible && Find<Label>(hours, l => l.Text.StartsWith("Nobody you've added")).Visible);
            Assert.False(Find<Button>(hours, b => b.Text.StartsWith("Next")).Enabled);

            WithDialog("Add employee", dialog =>
            {
                FillInPerson(dialog);
                Click(dialog, "OK");
            }, () => Click(hours, "Add a person..."));

            PumpUntil(() => Grids(hours)[0] is { Visible: true, Rows.Count: 1 });
            form.Close();
        });
    }

    [Fact]
    public void Approving_shows_what_to_check_and_the_period_can_be_reopened()
    {
        using var services = BuildServices();
        AddPerson(services);

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            var page = Open<Payroll.PayrollView>(form, "Past pay periods");
            var approve = Find<Button>(page, b => b.Text.StartsWith("Approve"));
            var reopen = Find<Button>(page, b => b.Text.StartsWith("Reopen"));
            PumpUntil(() => Grids(page)[0].Rows.Count == 1);
            Click(page, "Previous period");
            PumpUntil(() => ((string?)Grids(page)[1].Rows[0].Cells[0].Value)?.StartsWith($"{LastWeek.Start:MMM d, yyyy}") == true);
            Assert.False(reopen.Enabled);

            _expected = text => text.StartsWith("Approve the pay period") || text.StartsWith("The report was saved");
            var start = Shell.Start;
            Shell.Start = _ => { };
            approve.PerformClick();
            PumpUntil(() => reopen.Enabled && _messages.Count == 2);
            Shell.Start = start;
            Assert.Contains("Ada Lovelace has no hours worked", _messages[0]);
            Assert.False(approve.Enabled);

            Click(page, "Mark as sent");
            PumpUntil(() => HasButton(page, "Mark as not sent"));

            WithDialog("Reopen pay period", dialog =>
            {
                Find<TextBox>(dialog).Text = "Forgot the hours";
                Click(dialog, "OK");
            }, reopen.PerformClick);
            PumpUntil(() => approve.Enabled);
            Assert.False(reopen.Enabled);
            form.Close();
        });
    }

    [Fact]
    public void Adding_an_employee_makes_up_nothing_and_a_mistake_can_be_deleted()
    {
        using var services = BuildServices();
        Wait(() => services.GetRequiredService<SettingsService>().InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 10));
        var employees = services.GetRequiredService<EmployeeService>();
        _expected = text => text.StartsWith("Choose the first day") || text.StartsWith("Enter Ada Lovelace's pay")
            || text.StartsWith("Delete Ada Lovelace?");

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            var people = Open<Employees.EmployeesView>(form, "People");

            WithDialog("Add employee", dialog =>
            {
                Assert.All(Descendants(dialog).OfType<OptionalDatePicker>(), d => Assert.Null(d.Date));
                FillInPerson(dialog);

                Find<OptionalDatePicker>(dialog).Date = null;
                Click(dialog, "OK");
                PumpUntil(() => _messages.Count == 1);

                Find<OptionalDatePicker>(dialog).Date = LastWeek.Start;
                Find<NumericUpDown>(dialog).Value = 0;
                Click(dialog, "OK");
                PumpUntil(() => _messages.Count == 2);
                Assert.True(dialog.Visible);

                Find<NumericUpDown>(dialog).Value = 20;
                Click(dialog, "OK");
            }, () => Click(people, "Add employee..."));
            PumpUntil(() => Grids(people)[0].Rows.Count == 1);

            var ada = Assert.Single(Wait(employees.ListAsync));
            Assert.Equal((LastWeek.Start, null, null), (ada.HireDate, ada.EndDate, ada.BirthDate));

            Click(people, "Delete...");
            PumpUntil(() => Grids(people)[0].Rows.Count == 0);
            Assert.Equal(3, _messages.Count);
            form.Close();
        });

        Assert.Empty(Wait(employees.ListAsync));
    }

    [Fact]
    public void Editing_an_employee_asks_when_a_pay_change_starts()
    {
        var starts = new PayStartsDto([new DateOnly(2027, 1, 3), new DateOnly(2026, 12, 27), new DateOnly(2026, 12, 20)], new DateOnly(2026, 12, 27));
        var ada = new EmployeeDto(Guid.NewGuid(), "Ada", "Lovelace", "Ada Lovelace", new DateOnly(1990, 12, 10), new DateOnly(2020, 1, 6), null,
            EmploymentType.FullTime, CompensationType.Hourly, 20m, true, 50m, 10, TimeRecording.Daily, true, null, new Dictionary<Guid, decimal>());
        EmployeeInput? saved = null;

        RunSta(() =>
        {
            using var form = new Employees.EmployeeForm(ada, starts, input => { saved = input; return Task.CompletedTask; });
            form.Show();
            var choice = Find<ComboBox>(form, c => c.Items is [Choice<DateOnly>, ..]);
            Assert.Equal("Dec 27, 2026 (this pay period)", choice.Text);
            choice.SelectedIndex = 0;
            Find<Button>(form, b => b.Text == "OK").PerformClick();
            PumpUntil(() => saved is not null);
        });

        Assert.Equal(new DateOnly(2027, 1, 3), saved!.PayStartsOn);
    }

    [Fact]
    public void A_password_is_added_from_the_home_screen_and_asked_for_after_a_while()
    {
        using var services = BuildServices();
        AddPerson(services);
        const string password = "correct horse battery";

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            var home = Page<Home.HomeView>(form);
            PumpUntil(() => HasButton(home, "Add a password..."));

            using var code = OnDialog("Your recovery code", shown =>
            {
                Find<CheckBox>(shown).Checked = true;
                Click(shown, "OK");
            });
            WithDialog("Add a password", dialog =>
            {
                foreach (var box in Descendants(dialog).OfType<TextBox>())
                    box.Text = password;
                Click(dialog, "OK");
            }, () => Click(home, "Add a password..."));
            PumpUntil(() => !HasButton(home, "Add a password..."));
            Assert.True(services.GetRequiredService<SecurityService>().IsProtected);

            using var idle = new Security.IdleLock(services.GetRequiredService<SecurityService>()) { Minutes = 15 };
            idle.LockIfIdle(Environment.TickCount64 + 14 * 60_000); // not yet
            _expected = text => text.StartsWith("That isn't the password");
            WithDialog("Unlock WageTracker", dialog =>
            {
                Assert.Equal(0, form.Opacity);
                Find<TextBox>(dialog).Text = "wrong";
                Click(dialog, "Unlock");
                PumpUntil(() => _messages.Count == 1);
                Assert.True(dialog.Visible);
                PumpUntil(() => Find<Button>(dialog, b => b.Text == "Unlock").Enabled);
                Find<TextBox>(dialog).Text = password;
                Click(dialog, "Unlock");
            }, () => idle.LockIfIdle(Environment.TickCount64 + 15 * 60_000));
            Assert.Equal(1, form.Opacity);
            form.Close();
        });
    }

    [Fact]
    public void A_backup_is_restored_from_the_menu()
    {
        using var services = BuildServices();
        AddPerson(services);
        Wait(services.GetRequiredService<BackupService>().BackupAsync);
        var employees = services.GetRequiredService<EmployeeService>();
        var ada = Wait(employees.ListAsync).Single();
        Wait(async () => { await employees.DeleteAsync(ada.Id); return true; });

        RunSta(() =>
        {
            using var form = services.GetRequiredService<MainForm>();
            form.Show();
            PumpUntil(() => Page<Home.HoursStep>(form).Visible);
            _expected = text => text.StartsWith("Replace everything in WageTracker");
            WithDialog("Restore from a backup", dialog =>
            {
                PumpUntil(() => Grids(dialog)[0].Rows.Count == 1 && Find<Button>(dialog, b => b.Text == "Restore this one").Enabled);
                Click(dialog, "Restore this one");
            }, () => ((ToolStripMenuItem)form.MainMenuStrip!.Items[0]).DropDownItems.Cast<ToolStripItem>()
                .First(i => i.Text == "Restore &from a backup...").PerformClick());
            PumpUntil(() => !form.Visible);
            Assert.True(form.WasRestored);
        });

        Assert.Equal("Ada Lovelace", Assert.Single(Wait(employees.ListAsync)).FullName);
    }

    [Fact]
    public void Dividers_column_widths_and_window_sizes_are_remembered()
    {
        using var services = BuildServices();
        AddPerson(services);
        SavedLayout.File = Path.Combine(_folder, "layout.json");
        try
        {
            RunSta(() =>
            {
                double share = 0;
                float weight = 0, hoursWeight = 0;
                using (var form = services.GetRequiredService<MainForm>())
                {
                    form.Show();
                    var hours = Page<Home.HoursStep>(form);
                    PumpUntil(() => hours.Visible && Grids(hours)[0].Rows.Count == 1);
                    hoursWeight = Drag(Grids(hours)[0]);
                    var past = Open<Payroll.PayrollView>(form, "Past pay periods");
                    PumpUntil(() => Grids(past)[0].Rows.Count == 1);
                    weight = Drag(Grids(past)[0]);
                    form.Size = new Size(1000, 720); // moves the divider too, which isn't the user's doing
                    PumpUntil(() => true);
                    Assert.Null(SavedLayout.Get("divider: Past pay periods", 1));

                    var split = Find<SplitContainer>(past);
                    split.OnSplitterMoving(new SplitterCancelEventArgs(0, 0, 0, 0));
                    split.SplitterDistance = split.Height / 3;
                    share = (double)split.SplitterDistance / split.Height;
                    form.Close();
                }

                SavedLayout.File = SavedLayout.File; // reads the file again, as the next start does
                using (var form = services.GetRequiredService<MainForm>())
                {
                    form.Show();
                    Assert.Equal(new Size(1000, 720), form.Size);
                    var hours = Page<Home.HoursStep>(form);
                    PumpUntil(() => hours.Visible && Grids(hours)[0].Rows.Count == 1);
                    Assert.Equal(hoursWeight, Grids(hours)[0].Columns[0].FillWeight, 0.01f);
                    var past = Open<Payroll.PayrollView>(form, "Past pay periods");
                    PumpUntil(() => Grids(past)[0].Rows.Count == 1);
                    Assert.Equal(weight, Grids(past)[0].Columns[0].FillWeight, 0.01f);
                    var split = Find<SplitContainer>(past);
                    Assert.Equal(share, (double)split.SplitterDistance / split.Height, 0.01);
                    form.Close();
                }
            });
        }
        finally
        {
            SavedLayout.File = null;
        }

        // Drags the divider after the first column to the right with the mouse.
        float Drag(DataGridView grid)
        {
            var before = grid.Columns[0].FillWeight;
            var edge = grid.GetColumnDisplayRectangle(0, false).Right - 1;
            Mouse(grid, 0x200, 0, edge);
            Mouse(grid, 0x201, 1, edge);
            Mouse(grid, 0x200, 1, edge + 40);
            Mouse(grid, 0x202, 0, edge + 40);
            PumpUntil(() => true);
            Assert.True(grid.Columns[0].FillWeight > before, "The column didn't get wider.");
            return grid.Columns[0].FillWeight;
        }

        static void Mouse(Control control, int message, nint buttons, int x) => SendMessage(control.Handle, message, buttons, (10 << 16) | x);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"divider: Hours and days off\":[7],\"columns: People, 8\":[0,1],\"window: MainForm\":null}")]
    public void A_damaged_layout_file_is_ignored(string text)
    {
        using var services = BuildServices();
        AddPerson(services);
        SavedLayout.File = Path.Combine(_folder, "layout.json");
        File.WriteAllText(SavedLayout.File, text);
        try
        {
            RunSta(() =>
            {
                using var form = services.GetRequiredService<MainForm>();
                form.Show();
                var people = Open<Employees.EmployeesView>(form, "People");
                PumpUntil(() => Grids(people)[0].Rows.Count == 1);
                WithDialog("Hours and days off", dialog => Click(dialog, "Done"), () => Click(people, "Hours and days off..."));
                form.Close();
            });
        }
        finally
        {
            SavedLayout.File = null;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [Fact]
    public void Daily_overtime_is_off_until_it_is_turned_on_in_settings()
    {
        using var services = BuildServices();
        AddPerson(services);
        var settings = services.GetRequiredService<SettingsService>();

        RunSta(() =>
        {
            using var form = services.GetRequiredService<SettingsForm>();
            form.Show();
            var daily = Find<CheckBox>(form, c => c.Text == "Also after");
            var hours = Find<TextBox>(form, t => t.AccessibleName == "Hours in a day before overtime");
            PumpUntil(() => hours.Text == "8.00");
            Assert.False(daily.Checked || hours.Enabled);

            daily.Checked = true;
            hours.Text = "8:30";
            Click(Page<GeneralSettingsPage>(form), "Save");
            PumpUntil(() => hours.Text == "8.50");
            Assert.Equal(8.5m, Wait(settings.GetGeneralAsync).Payroll.DailyOvertimeThresholdHours);

            daily.Checked = false;
            Click(Page<GeneralSettingsPage>(form), "Save");
            PumpUntil(() => Wait(settings.GetGeneralAsync).Payroll.DailyOvertimeThresholdHours is null);
            form.Close();
        });
    }

    [Fact]
    public void A_low_overtime_rate_shows_a_warning()
    {
        RunSta(() =>
        {
            using var form = new Employees.EmployeeForm(null, null, _ => Task.CompletedTask);
            form.Show();
            bool Warned() => Descendants(form).OfType<Label>().Any(l => l.Visible && l.Text.StartsWith("This is less than time and a half"));
            var rate = Find<ComboBox>(form, c => c.Items.Count == 3 && c.Items[0]!.ToString() == "The regular rate");
            var left = rate.Left;
            Assert.False(Warned());

            rate.SelectedIndex = 0;
            Assert.True(Warned());
            Assert.Equal(left, rate.Left); // the fields stay where they are
            rate.SelectedIndex = 1;
            Assert.False(Warned());

            // Someone on a salary without overtime isn't warned about.
            rate.SelectedIndex = 0;
            Find<ComboBox>(form, c => c.Items.Count == 2 && c.Items[0]!.ToString() == "Hourly").SelectedIndex = 1;
            Find<CheckBox>(form, c => c.Text.StartsWith("Gets paid extra")).Checked = false;
            Assert.False(Warned());
        });
    }

    [Fact]
    public void Only_one_copy_opens_a_database()
    {
        var path = Path.Combine(_folder, "one.db");

        using (var first = SingleInstance.TryStart(path))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryStart(path.ToUpperInvariant()));
            using var other = SingleInstance.TryStart(Path.Combine(_folder, "two.db"));
            Assert.NotNull(other);
        }
        using var again = SingleInstance.TryStart(path);
        Assert.NotNull(again);
    }

    [Fact]
    public void Unexpected_errors_are_logged_and_expected_ones_are_not()
    {
        var log = new RecordingErrorLog();
        RunSta(() =>
        {
            Ui.ErrorLog = log;
            try
            {
                Ui.ShowError(null, new DomainException("Not allowed."));
                Ui.ShowError(null, new InvalidOperationException("Boom."));
            }
            finally
            {
                Ui.ErrorLog = null;
            }
        });

        var logged = Assert.Single(log.Errors);
        Assert.Equal("Boom.", logged.Message);
        Assert.Equal("Problem: Not allowed.", _messages[0]);
        Assert.Equal(
            $"Problem: Something went wrong.\n\nBoom.\n\nThe details were saved to the error log in {log.Folder}.", _messages[1]);
    }

    private sealed class RecordingErrorLog : IErrorLog
    {
        public List<Exception> Errors { get; } = [];

        public string Folder => @"C:\Logs";

        public void Log(string context, Exception error) => Errors.Add(error);
    }

    private ServiceProvider BuildServices() => new ServiceCollection()
        .AddWageTrackerApplication()
        .AddWageTrackerInfrastructure(o =>
        {
            o.DatabasePath = Path.Combine(_folder, "test.db");
            o.ReportsFolder = Path.Combine(_folder, "Reports");
            o.BackupsFolder = Path.Combine(_folder, "Backups");
            o.LogsFolder = Path.Combine(_folder, "Logs");
        })
        .AddWageTrackerForms()
        .BuildServiceProvider();

    private static WorkWeek LastWeek => WorkWeek.Containing(DateOnly.FromDateTime(DateTime.Today)).Previous();

    /// <summary>Sets up weekly payroll with one person, paid $20 an hour.</summary>
    private static Guid AddPerson(IServiceProvider services, TimeRecording recording = TimeRecording.Daily) => Wait(async () =>
    {
        await services.GetRequiredService<SettingsService>().InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 10);
        return (await services.GetRequiredService<EmployeeService>().CreateAsync(new EmployeeInput(
            "Ada", "Lovelace", new DateOnly(1990, 12, 10), new DateOnly(2020, 1, 6), null,
            EmploymentType.FullTime, CompensationType.Hourly, 20m, false, 50m, 10, recording))).Id;
    });

    /// <summary>Fills in the Add employee window for someone paid $20 an hour since last week.</summary>
    private static void FillInPerson(Form dialog)
    {
        var names = Descendants(dialog).OfType<TextBox>().Where(t => t.Parent is TableLayoutPanel).ToList();
        (names[0].Text, names[1].Text) = ("Ada", "Lovelace");
        Find<OptionalDatePicker>(dialog).Date = LastWeek.Start;
        Find<NumericUpDown>(dialog).Value = 20;
    }

    private static decimal? WeeklyHours(IServiceProvider services, Guid employeeId) =>
        Wait(() => services.GetRequiredService<TimeEntryService>().GetWeeklyHoursAsync(employeeId, LastWeek.Start))?.Hours;

    private static T Page<T>(Form form) where T : Control => Find<T>(form);

    private static T Open<T>(Form form, string title) where T : Control
    {
        Find<RadioButton>(form, b => b.Text == title).Checked = true;
        return Find<T>(form);
    }

    private static bool HasButton(Control root, string text) => Descendants(root).OfType<Button>().Any(b => b.Text == text && b.Visible);

    private static void Click(Control root, string text) => Find<Button>(root, b => b.Text.Contains(text)).PerformClick();

    /// <summary>Types into the first person's first week without leaving the cell.</summary>
    private static void Type(Control page, string text)
    {
        var grid = Grids(page)[0];
        grid.CurrentCell = grid.Rows[0].Cells[1];
        grid.BeginEdit(selectAll: true);
        grid.EditingControl!.Text = text;
        grid.NotifyCurrentCellDirty(true);
    }

    /// <summary>Types into a cell without leaving it.</summary>
    private static void TypeInto(DataGridView grid, int row, int column, string text)
    {
        grid.CurrentCell = grid.Rows[row].Cells[column];
        grid.BeginEdit(selectAll: true);
        grid.EditingControl!.Text = text;
        grid.NotifyCurrentCellDirty(true);
    }

    /// <summary>Runs <paramref name="open"/>, which shows a modal dialog, and works the dialog from its message loop.</summary>
    private static void WithDialog(string title, Action<Form> use, Action open)
    {
        Exception? failure = null;
        var used = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            if (WinFormsApp.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == title) is not { } dialog)
                return;
            timer.Stop();
            used = true;
            try
            {
                use(dialog);
            }
            catch (Exception ex)
            {
                failure = ex;
                dialog.Close();
            }
        };
        timer.Start();
        open();
        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
        Assert.True(used, $"\"{title}\" didn't open.");
    }

    /// <summary>Works a dialog that opens on its own later. Dispose the result to stop waiting for it.</summary>
    private static System.Windows.Forms.Timer OnDialog(string title, Action<Form> use)
    {
        var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            if (WinFormsApp.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == title) is not { } dialog)
                return;
            timer.Stop();
            use(dialog);
        };
        timer.Start();
        return timer;
    }

    /// <summary>Runs <paramref name="test"/> on a UI thread, recording message boxes and unhandled errors.</summary>
    private void RunSta(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = Ui.MessageBoxShow;
            Ui.MessageBoxShow = (_, text, buttons, icon) =>
            {
                // Information and Asterisk are the same value, so compare rather than print the name.
                _messages.Add($"{(icon == MessageBoxIcon.Information || _expected(text) ? "Information" : "Problem")}: {text}");
                // "No" to leaving something unsaved, so tests see that it is kept.
                return buttons == MessageBoxButtons.YesNo ? DialogResult.No : DialogResult.OK;
            };
            WinFormsApp.ThreadException += (_, e) => _messages.Add($"Unhandled: {e.Exception}");
            try
            {
                test();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Ui.MessageBoxShow = previous;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
    }

    private void PumpUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            WinFormsApp.DoEvents();
            if (_messages.Any(m => !m.StartsWith("Information:")))
                Assert.Fail(string.Join("\n", _messages));
            if (done())
                return;
            if (clock.Elapsed > TimeSpan.FromSeconds(15))
                Assert.Fail("Timed out waiting for the UI." + string.Join("\n", _messages));
            Thread.Sleep(10);
        }
    }

    private static T Wait<T>(Func<Task<T>> work) => Task.Run(work).GetAwaiter().GetResult();

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(c => Descendants(c).Prepend(c));

    private static T Find<T>(Control root, Func<T, bool>? match = null) where T : Control =>
        Descendants(root).OfType<T>().First(c => match?.Invoke(c) ?? true);

    private static List<DataGridView> Grids(Control root) => Descendants(root).OfType<DataGridView>().ToList();
}
