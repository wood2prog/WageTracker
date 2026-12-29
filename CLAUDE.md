# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project status

All four layers exist: domain, application, infrastructure, and the WinForms UI. Requirements come from [Specs.txt](Specs.txt). When you add projects or commands, update this file to match.

## Build and test

.NET 10, solution file `WageTracker.slnx`.

- Build: `dotnet build`
- Test: `dotnet test`
- One test: `dotnet test --filter "FullyQualifiedName~PayPeriodScheduleTests"`
- Run the app: `dotnet run --project src/WageTracker.WinForms`. It uses the real database under `%LOCALAPPDATA%` and writes a backup to Documents when it closes.
- Build the installer: `dotnet build installer -c Release` produces `installer\bin\Release\WageTracker.msi`.

Shared project settings are in `Directory.Build.props` (and `tests/Directory.Build.props`), and package versions are in
`Directory.Packages.props`, so a project names a package without a version. Warnings are errors. GitHub Actions
(`.github/workflows/test.yml`) builds and tests every push.

Layout:

- `src/WageTracker.Domain` has no dependencies and targets `net10.0`. Folders: `Calendar` (WorkWeek), `Employees`, `TimeTracking` (TimeEntry, WeeklyHours), `TimeOff`, `Company` (`CompanyProfile`: name and logo), `Payroll` (schedules, `PayrollSettings`, `PayStatement` calculation from `PayInputs`, and `PayrollRun` locking).
- `src/WageTracker.Application` references only Domain. It contains:
  - `Abstractions`: the ports Infrastructure implements. These are the repositories (in `Repositories.cs`), `IPayrollReportWriter`, `ITableReportWriter`, `IImageValidator`, `IDatabaseBackup`, `IDatabaseRestore`, `IDatabaseProtection`, `IErrorLog`, and `IClock`.
  - One use-case service per area: `EmployeeService`, `TimeEntryService`, `TimeOffService`, `SettingsService`, `HolidayService`, `PreferencesService` (`AppPreferences`: the app's own behavior, such as backup folders and locking), `BackupService` (back up and restore), `SecurityService` (the password), and `PayrollService`. `TeamHoursService` reads the whole team's hours for a period, for the home screen.
  - `Reports`: the pay period reports the Payroll tab lists. Each implements `IPeriodReport` (name, whether the period must be finalized, `CreateAsync(date)`) and is registered in `AddWageTrackerApplication()`, in list order. `ReportService` lists them and creates one by name. There are three: `PayrollPeriodReport` re-exports the accountant's report (finalized periods only); `HoursSummaryReport` lists each employee's total compensated hours; and `RegularAndOvertimeHoursReport` shows the hourly rate and splits those hours into regular and overtime (no pay amounts). The two hours reports work on open periods as a preview and describe themselves as a `ReportTable`, which `ITableReportWriter` draws; the payroll report has its own layout and `IPayrollReportWriter`. A new table report is one class plus its registration.
  - `AddWageTrackerApplication()`, which registers the services.
- Services take and return DTO records and never hand domain entities to the UI. Every change goes through a domain method. Before changing a date or time, a service checks it isn't in a locked pay period, with the queries that read only the periods (`ListLockedPeriodsAsync`).
- `History/`: `Logged…Repository` classes wrap every repository and record each write in the append-only `change_log` through `ChangeRecorder`. `Descriptions` puts records into words. A new field on an entity needs a `Part` there, and a new repository that holds user data needs a logged wrapper, registered with `AddLogged` in Infrastructure.
- Repositories save each write immediately. No use case changes more than one aggregate, so there is no unit of work.
- `src/WageTracker.Infrastructure` references Application. It contains:
  - SQLite repositories written by hand with `Microsoft.Data.Sqlite.Core` and `SQLite3MC.PCLRaw.bundle`, a SQLite with encryption. Don't reference `Microsoft.Data.Sqlite`, which brings a second SQLite without it. There is no ORM: repositories rebuild domain objects through their public load constructors.
  - The QuestPDF report writers (Community license). `PdfLayout` holds the page they share: header with company and logo, period, preview notice, and page numbers.
  - `DatabaseFile` works on database files: it copies the raw file while holding SQLite's write lock (the online backup API can't copy between plain and encrypted), checks it, changes its key, and wraps an encrypted database with its `KeyEnvelope` into one `.wtbackup` file. `SqliteConnectionFactory` holds the key once unlocked, swaps in another file (`Replace`), and copies the database next to itself before migrating it.
  - `KeyEnvelope`: the database's random key, sealed with the password and separately with the recovery code. It is in `wagetracker.key` next to the database and in every protected backup. The database counts as protected if it isn't a plain SQLite file and the key file exists.
  - `SqliteDatabaseBackup`, `SqliteDatabaseRestore`, and `SqliteDatabaseProtection`. `BackupFolder` has the backup names.
  - `FileErrorLog`, which appends unexpected errors with their stack traces to `WageTracker.log`. Past 1 MB the file is renamed to `WageTracker.old.log`, so at most two are kept. It never throws.
  - `AddWageTrackerInfrastructure()`, which registers them.
- `src/WageTracker.WinForms` (`net10.0-windows`, assembly `WageTracker.exe`) is the composition root and references Application and Infrastructure. It contains:
  - `Program`: wires DI, runs `SetupForm` when `SettingsService.IsConfiguredAsync()` is false (and exits if setup is closed before it saves), runs `MainForm` (again if a backup was restored), then calls `BackupService.BackupAsync()` on exit. Before that it allows one running copy (`SingleInstance`), asks for the password, and offers to restore a backup if the database can't be read. Windows opened with services are registered in `AddWageTrackerForms()`. It sets `Ui.ErrorLog` and logs unhandled, unobserved-task, and backup errors.
  - `Security/`: the password dialogs and `IdleLock`, which makes the windows invisible and shows `UnlockForm` after a while without use. `FormClosing` handlers must let `CloseReason.ApplicationExitCall` through, since that is how the lock screen closes the app. `Restoring/RestoreForm` lists and restores backups. Don't name a folder `Backup…`; `.gitignore` skips those.
  - `MainForm`: a File menu (Settings, change history, back up, restore, lock, open reports/backups/error log folders), an About item at the right end of the menu bar (`AboutForm`, which shows the version from the csproj), and buttons that switch between the pages `HomeView` (This pay period), `EmployeesView` (People), and `PayrollView` (Past pay periods: preview, finalize, reopen, mark as sent, and a report drop-down with a Create button). Each page implements `IView` and reloads when selected. `TimeView` (one employee's work week: shifts typed into `ShiftGrid`, or the weekly total for weekly employees) opens in a `TimeForm` window. `ShiftGrid` saves a row when it is left; call `CommitAsync` before leaving the week. `ShiftText` reads typed times.
  - The UI says approve, pay before taxes, and shift where the code says finalize, gross pay, and time entry. Dates in messages read "Dec 20, 2026".
  - "Today" comes from `IClock`, never `DateTime.Today`.
  - `Home/`: the guided path. `HomeView` loads `PayrollService.GetPathAsync`, decides which step can open, and does the work; `HoursStep`, `CheckStep`, `ApproveStep`, and `SendStep` (all `StepPage`) only show things and raise events. `PathBar` draws the steps, and `PayMath` explains a statement in sentences. Before leaving the hours step, call `CommitAsync`, which saves the cell being typed in.
  - `Setup/`: the first-time wizard, built from the same `StepPage` and `PathBar`. `SetupForm` saves the schedule, payday, and holidays together through `InitializeAsync` when the holidays step is left; the people step then adds employees one at a time. The holidays offered are `CommonHoliday.All` in the domain.
  - Use `Common/OptionalDatePicker` for a date the user has to choose or can leave out. It starts blank instead of showing today.
  - Colors come from `Common/Theme.cs`, which follows high contrast mode. Open files, folders, and emails through `Common/Shell.cs`, so tests can record it.
  - `Settings/SettingsForm` has one control per tab. `GeneralSettingsPage` and `BackupsPage` are a `SavedPage`, edited and saved as a whole; `TimeOffTypesPage`, `HolidaysPage`, and `SecurityPage` save on each change.
  - `Common/SavedLayout` remembers window sizes, dividers, and column widths in `layout.json` next to the database. End a grid's columns with `.Remember("name")` and give `Build.Split` a name; `AppForm` handles the size of resizable windows. Tests leave `SavedLayout.File` unset.
  - Turn off buttons that need a selected row with `grid.EnableWhen<TRow>(...)`.
  - Don't hide a single `Field` or `Note` in a dialog: the table fills its cells in order, so everything after it moves. Change its text instead.
  - Forms are laid out in code, not the designer, using the helpers in `Common/Build.cs`. Dialogs derive from `DialogForm`, whose OK button runs `SaveAsync` and stays open if it throws. Wrap service calls in `Ui.RunAsync`, which shows the message for the expected exceptions (plus the UI's own `InputException`). `Ui.ShowError` writes any other exception to `Ui.ErrorLog`, which tests leave unset. All message boxes go through `Ui.MessageBoxShow` so tests can record them.
  - Hours can be typed as `7.5` or `7:30`. `Formats.TryParseHours` converts them to decimal hours before they reach a service.
  - `Resources/WageTracker.png` is the source logo. `WageTracker.ico` is made from it (16–256 px) and serves as both the exe icon and, embedded, the icon `AppForm` gives every form.
  - Watch the `System.Windows.Forms.Application` vs. `WageTracker.Application` namespace clash; alias it as `WinFormsApp`.
- `installer/` is a WiX 6 SDK project (`WageTracker.Installer.wixproj` and `Package.wxs`) and isn't in the solution.
  - Before building, it publishes the WinForms app self-contained for win-x64 into `%TEMP%\WageTracker.Installer\publish`. The staging folder is kept outside OneDrive because sync placeholders block its cleanup.
  - The MSI installs per machine to Program Files, with Start menu and desktop shortcuts and a WixUI_InstallDir UI that has no license page.
  - The package version comes from `WageTracker.exe`, so bump `<Version>` in the WinForms csproj for each release. Never change the `UpgradeCode`.
- `StorageOptions` sets the storage locations. The database defaults to `%LOCALAPPDATA%\WageTracker\wagetracker.db`, outside OneDrive. Reports default to `Documents\WageTracker Reports`, backups to `Documents\WageTracker Backups`, and the error log to `%LOCALAPPDATA%\WageTracker\logs`.
- **Schema**: migrations live in `Persistence/Schema.cs` and run automatically on first connection, tracked with `PRAGMA user_version`. Never edit a shipped migration; append a new one. Decimals are stored as invariant text so rates and money stay exact. Dates are `yyyy-MM-dd`, and date-times are local `yyyy-MM-ddTHH:mm:ss.fffffff`.
- Tests use xUnit. Application tests use the in-memory fakes in `tests/WageTracker.Application.Tests/Fakes.cs`. Infrastructure tests use a temp-folder database (`TempDatabase`) and include end-to-end tests that wire the real DI container. `tests/WageTracker.WinForms.Tests` has smoke tests that open the real forms on an STA thread against a temp database and pump messages until the async loads finish.
- Business rule violations throw `DomainException`. A missing record throws `NotFoundException`, and missing settings throw `SettingsNotConfiguredException`. The UI shows the message for all three.

## Purpose

A desktop app for tracking employee time and wages.

## Intended architecture (layered)

Dependencies point inward, toward Domain:

1. **UI**: WinForms.
2. **Application / Services**: use cases and orchestration.
3. **Domain / Core**: entities and business rules. **The domain model is the source of truth.** Changes anywhere in the app should flow through the model, and the UI and persistence should reflect it rather than hold their own copies of the rules.
4. **Infrastructure**: SQLite, files, and external APIs.

Domain entities named in the spec: `Employee`, `TimeEntry`, `CompensatedTimeOff` (covers vacation, holiday, and sick days), and `PayPeriod`. The spec's "etc." means more entities are expected.

## Domain rules from the spec

- **TimeEntry**: a start date/time, an end date/time, and unpaid break minutes, which are taken off its hours (each week an entry touches gets its share). An entry can't last longer than 24 hours, can't end in the future, and can't overlap another entry for the same employee. Back-to-back entries are allowed. New entries go through `TimeEntry.Record`.
- **Daily or weekly hours**: each employee's `TimeRecording` says how hours worked are entered.
  - `Daily`: time entries with a start and end.
  - `Weekly`: one `WeeklyHours` total per work week, going through `WeeklyHours.Record`. The week must have started, and the total must be more than 0 and at most 24 hours for each day employed that week.
  - New time entries require `Daily`, and new weekly totals require `Weekly`. Switching keeps what was already entered, and it is still paid.
  - A week can't have both time entries and a weekly total. A week's worked hours are its entries plus its total.
  - `TimeEntryService` handles both.
- **Hours and money**: the model stores both as decimals with two decimal places (0.00). The UI may accept hour:minute input, but it converts that to decimal hours before it reaches the model.
- **Work week**: the spec says "Saturday midnight to Saturday midnight," which means **Sunday 00:00 up to, but not including, the next Sunday 00:00**. Sunday is the first day of the week and Saturday is the last.
- **Pay period**: the user picks one week, two weeks, or one month. Pay periods are built from whole weeks. For the monthly option, **a week belongs to the month its Sunday falls in**. The monthly period runs from the first Sunday of the month through the Saturday after the last Sunday of the month, so it can end in the next month. Any days before the month's first Sunday belong to the previous month's period. Example: September 2026 runs Sun Sept 6 – Sat Oct 3, and Sept 1–5 fall in August's period.
  - **Two-week option**: the user sets an anchor Sunday, and periods repeat every 14 days from it without regard to month boundaries.
- **Payout date**: a fixed day of the month from 1 to 28, set in settings. Capping it at 28 means the day exists in every month. A period is paid on the first payout day that falls strictly after its last Saturday. This applies to every schedule, so several weekly periods can share one payout date. It can also push the payout into the month after next. Example: September's period ends Oct 3, so with a payout day of the 1st it's paid Nov 1.
- **Settings page**: all of these are set there:
  - in `PayrollSettings`, the payout day and pay schedule;
  - the overtime threshold and the "time off counts toward overtime" option;
  - time-off types and the holiday calendar;
  - in `CompanyProfile`, the company name (optional, up to 100 characters) and logo (optional PNG or JPEG, up to 2 MB, stored in the database), both shown in the report header;
  - in `AppPreferences`, the days of backups to keep (1–365, default 10), the backups folder and a second one, the minutes before locking (default 15, 0 for never), whether the offer of a password was declined, and the hours over which a week is asked about in the check step (default 70, edited on the General tab).
- **Backups**:
  - The UI calls `BackupService.BackupAsync()` when the app exits, and `PayrollService` calls it before finalizing or reopening.
  - Each backup is a checked copy of the database file named `WageTracker yyyy-MM-dd HH-mm-ss.db` (`.wtbackup` if protected), saved in the chosen folder or `Documents\WageTracker Backups`, with a copy in the second folder. An unavailable folder gives a warning, never a failure.
  - Restoring keeps the replaced database as `WageTracker replaced …`, which is never pruned. If the app is open with a password, the restored database gets that password.
  - The payroll PDF is never encrypted; the owner decided this.
  - A backup identical to the newest one is skipped. One that fails SQLite's integrity check is discarded, and nothing is deleted.
  - Pruning keeps every backup from the newest day, the last one of each of the configured number of days, and the last one of each of 8 weeks and 12 months. Only files whose names match that exact pattern are ever deleted.
- **Employee**: first and last name, optional birthdate, hire date, optional end date, full-time or part-time, overtime percentage, vacation days permitted, and more fields to come.
  - New employees go through `Employee.Hire`, which refuses pay of zero; so does `ChangePayTerms`. The constructors don't, because earlier versions saved it.
  - `EmployeeService.DeleteAsync` is for someone added by mistake. It refuses anyone with hours, days off, or a statement in a locked run.
- **Employment dates**:
  - Both the hire date and the end date are inclusive.
  - Time entries and time off outside employment are refused. An entry that ends exactly at midnight after the last day is allowed.
  - Holidays are credited only on days the employee was employed.
  - Payroll includes only employees who were employed on at least one day of the period.
  - Salaried pay for a partial week is weekly salary ÷ 5 for each Monday–Friday employed.
  - The vacation allowance is **not** prorated in the hire or end year.
  - In a leaver's final period (the one containing their end date), unused vacation is paid out, and salaried overtime earned that period is paid then instead of being deferred.
  - The end date can't be set inside a locked period, or changed once the period it was in is locked, because final pay is settled there. Neither date can be moved so that recorded time falls outside employment.
- **Pay terms**: employment type, compensation, and overtime percentage are one `PayTerms` record.
  - `Employee.PayTerms` holds the newest; `PastPayTerms` holds the ones it replaced, each with the last day it applied. Use `PayTermsOn(date)` or `AsOf(date)` for a given day.
  - A change starts on the first day of a pay period that isn't locked (by default the current one), or on or before the hire date to replace the terms entirely.
  - `PayStatement.Calculate` pays the whole period on the terms of its first day.
- **Full-time vs. part-time**: only full-time employees get compensated time off (holidays, vacation, and other types) and the year-end vacation payout. Part-time employees are paid only for hours worked, plus overtime.
- **Compensation types**: hourly and salary. Salary pays annual ÷ 52 for each week in the period.
  - **Compensated hours** (`PayStatement.CompensatedRegularHours`/`CompensatedOvertimeHours`, and per week in `WeekDto.TotalHours`), used by the hours reports and the payroll report's Total hours column: for hourly, the regular and overtime hours. For salary, each week stores `SalaryHours` (the overtime threshold ÷ 5 per weekday employed), whatever hours were recorded; overtime counts only if eligible, in the week it's earned. Each statement stores `OvertimeEligible` for this.
- **Overtime**:
  - Overtime is hours over the weekly threshold. The default threshold is 40, and it can be changed in settings.
  - Overtime is figured for each week, never across a whole pay period.
  - By default, compensated time off counts toward the threshold ("regardless how it was come by"). A setting turns this off.
  - `PayrollSettings.DailyOvertimeThresholdHours` (null, the default, is off) also makes hours over it in one calendar day overtime. A week's overtime is the larger of its daily and weekly overtime, so no hour counts twice. Weekly totals have no days, so the check step points them out when it is on. Double time isn't supported.
  - Below time and a half (`PayTerms.UsualLeastOvertimePercentage`), `EmployeeForm` warns, and the check step asks if there is overtime to pay.
  - The overtime percentage is a premium on top of the rate: 50 means 1.5×.
  - Salaried employees get overtime only if their compensation is marked overtime-eligible. The hourly rate for a salaried employee is weekly salary ÷ threshold. Salaried overtime is recorded on the week it's earned but paid in the **next** pay period.
- **Compensated time-off types**: users can add types in settings. Each type carries its default hours per day, and together those defaults are the global table. The built-in Vacation and Holiday types can't be archived. Types in use are archived, never deleted.
  - Each employee can have their own table of hours per type. It is optional.
  - Lookup rule: use the employee's value if one is set, and otherwise fall back to the type's default. Keep this resolution in the domain layer.
  - Each booking is one whole day; partial days aren't supported. An employee can have at most one day off per date.
- **Company holidays**: holidays are never booked for individual employees. The holiday calendar in settings credits every full-time employee automatically, at the Holiday type's hours (after any employee override).
  - Each holiday has a recurring rule: a fixed date (Dec 25), the nth weekday of a month (4th Thursday of November), or the last weekday of a month (last Monday of May).
  - When the rule's date is inconvenient, such as on a weekend, the user sets an observed date for that year. It must be within 7 days of the rule's date and can fall in the neighboring year.
  - No other time off can be booked on a company holiday.
- **Vacation**: the permitted days are per calendar year and are checked off as they're used. Booking beyond the allowance is refused. `PayrollSettings.UnusedVacation` decides what happens to unused days in the period that contains Dec 31: paid out (the default), carried over, or lost. Carried days are stored on the locked statement (`VacationDaysCarriedOver`), and `VacationCarry.DaysCarriedIntoAsync` reads them, or estimates them while that period is open. A leaver is always paid for theirs. The payout is days × vacation hours × hourly rate. For salaried employees, that rate is weekly salary ÷ threshold.
- **Locking**: when the report for the payroll accountant is created, the period's `PayrollRun` locks. It stores each `PayStatement` (including the employee's name) and the company name and logo as a snapshot, and nothing dated inside a locked period can change. Reports for a locked period use those stored values, not the current ones.
  - Periods are finalized **in order**: only the period right after the latest locked one can be finalized, and only after it has ended. The first one finalized must be the earliest with hours, and hours can't be entered before it afterward.
  - The report is written before the run is saved, so a failed report leaves the period open. `PayrollService.CheckAsync` lists things to look at first, such as missing hours; it never blocks, but the guided path asks for an answer to each. `AnswerCheckAsync` saves an answer under the check's key, which includes its figures, so the check comes back if they change.
  - `PayrollService.ReopenAsync` reopens only the **latest** locked period, with a reason, unless the schedule changed since. It deletes the run and keeps a `PayrollReopening` record. Reports finalized again carry a `CorrectionNumber` and get their own file name.
  - `PayrollRun.SentAt` is when the user said the report went to the accountant. It is the only thing about a locked run that can change (`SetSentAsync`).
  - `PayrollService.GetPathAsync` picks the period to work on: the earliest locked one not sent, else the one after the latest locked, else the first with hours, else the last ended one.
  - The report is a **PDF**. For each employee it shows the pay lines (base, overtime including carried-over overtime, deferred overtime, vacation payout, gross) and a week-by-week table of worked, time-off, regular, and overtime hours. Grand totals come at the end. Infrastructure writes it through `IPayrollReportWriter`.
- **Changing the pay schedule**: a new schedule takes effect the day after the last locked period (`PayrollSettings.ScheduleEffectiveFrom`). The first new period is trimmed to start on that Sunday. Dates before it belong to locked runs, so look those runs up rather than asking the schedule.
