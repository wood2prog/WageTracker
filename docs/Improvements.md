# Improvements backlog

Findings from the structure and cleanliness review on 2026-10-07, in the order we plan to work through them.
Check an item off when it's done, and note anything decided along the way under it.

## 1. Store names and company details in locked payroll runs

- [x] Done

Done with migration 6. `PayStatement.EmployeeName` is set in `Calculate`, and `PayrollRun.Lock` takes the company name and
logo. Previews and locked runs both read names from the statements, so `PayrollService` no longer needs the employee list
for them. Runs locked before the migration got the names and company details current at upgrade time.

**Problem:** A locked run's statements store rates and hours but not the employee's name. `PayrollService.ToDtos` looks
names up from the current employee list, and `PayrollService.Report` uses the current company name and logo. Re-exporting
a finalized period after a rename shows the new name, which breaks the rule that nothing in a locked period changes.

**Where:** `src/WageTracker.Application/Payroll/PayrollService.cs` (`ToDtos`, `Report`, `ExportReportAsync`),
`SqlitePayrollRunRepository`, `PayStatement`/`PayrollRun`.

**Fix:** Add a migration with `employee_name` on `pay_statements` and `company_name`/`company_logo` on `payroll_runs`, with
current values filled in for existing rows. Capture them at lock time and read them back for locked runs. Drop the
`"(unknown employee)"` fallback for locked runs.

## 2. Add a log file for unexpected errors

- [x] Done

`IErrorLog` is an Application port; `FileErrorLog` writes `WageTracker.log` under `StorageOptions.LogsFolder` and keeps one
`WageTracker.old.log` once the file passes 1 MB. The error dialog says where the log is, and File > Open error log folder
opens it. Expected errors (rule violations, missing records, bad input) aren't logged.

**Problem:** Unexpected exceptions only show `ex.Message` in a dialog (`Ui.ShowError`), so the stack trace is lost.
During the real-data trial there's nothing to look at after the fact.

**Fix:** Write a small file log under `%LOCALAPPDATA%\WageTracker\logs` (rotate or cap its size). Log from
`Ui.ShowError` for unexpected errors, `Application.ThreadException`, `TaskScheduler.UnobservedTaskException`,
`AppDomain.UnhandledException`, the catch in `Program.Main`, and backup failures.

## 3. Share build settings and add CI

- [ ] Done

**Problem:** `TargetFramework`, `Nullable`, and `ImplicitUsings` are repeated in all 8 csproj files, and the four test
packages are pinned separately in 4 test projects. There's no `.editorconfig` and no CI.

**Fix:** Add `Directory.Build.props` (shared properties, `TreatWarningsAsErrors`), `Directory.Packages.props` (central
package versions), an `.editorconfig`, and a GitHub Actions workflow that runs `dotnet test` on `windows-latest`.
Doing this before the refactors below gives them a safety net. Update CLAUDE.md.

## 4. Move business rules out of the UI and use one clock

- [ ] Done

**Problem:** `TimeView` repeats rules that live in the domain:

- `OnBookDayOff` decides who can book time off (`EmploymentType != FullTime`) and which types are bookable
  (`Kind != Holiday && !IsArchived`).
- `LoadWeekAsync` checks `FullTime` again.

These belong to `Employee.GetsCompensatedTimeOff` and `Employee.BookTimeOff`. The UI also calls `DateTime.Today` in
about a dozen places while the services use `IClock`.

**Fix:** Add `GetsCompensatedTimeOff` to `EmployeeDto`, add `TimeOffService.ListBookableTypesAsync()`, and give the UI
"today" from the same `IClock` (for example through DI) so the smoke tests can control it.

## 5. Use one API for general settings

- [ ] Done

**Problem:** `SettingsService` has two ways to change general settings. The UI uses only `SaveGeneralAsync` and
`InitializeAsync(GeneralSettingsInput)`. The per-field setters (`ChangeScheduleAsync`, `SetPayoutDayOfMonthAsync`,
`SetOvertimeThresholdHoursAsync`, `SetTimeOffCountsTowardOvertimeAsync`, `SetCompanyNameAsync`, `SetCompanyLogoAsync`,
`SetBackupsToKeepAsync`) and `InitializeAsync(ScheduleInput, int)` are called only from tests or not at all.

**Fix:** Remove them and move their tests onto the whole-page path.

## 6. Remove dead code and make DTO files consistent

- [ ] Done

- `PayrollRunStatus.Open` is never saved; runs are written only when locked. Decide whether to drop it.
- `IPayrollRunRepository.GetByPeriodStartAsync` has no caller outside tests.
- `TimeEntryService.cs` declares `TimeEntryDto` and `WeeklyHoursDto` inline. Move them to `TimeTrackingDtos.cs`, as the
  other areas do.

## 7. Split company and app preferences out of `PayrollSettings`

- [ ] Done

**Problem:** `PayrollSettings` holds the company name, logo, and backup count, which have nothing to do with payroll.
Settings are saved as one record, so adding a holiday rewrites the logo blob and deletes and reinserts the whole
holiday calendar. `TimeOffCountsTowardOvertime` is the only property with a public setter.

**Fix:** Move the name and logo to a `CompanyProfile` and the backup count to an app-preferences object, each with its
own repository. They can stay in the same table, or move to new ones through a migration. Replace the public setter
with a method. Item 1's snapshot reads the company details from the new place.

## 8. Bundle the inputs to `PayStatement.Calculate`

- [ ] Done

**Problem:** `Calculate` takes 7 parameters, and `weeklyTotals` was added as an optional parameter after `previous`.
The next input (bonuses, deductions, reimbursements) will make this worse.

**Fix:** Introduce a record such as `PayInputs(Entries, WeeklyTotals, TimeOff, Previous)` and make every field required.

## 9. Build tabular reports from one format-neutral model

- [ ] Done

**Problem:** Each new tabular report needs a new `IPeriodReport` class, a new method on `IHoursReportWriter`, and a
matching method in `PdfHoursReportWriter`.

**Fix:** Have Application build a `ReportTable` (title, columns, rows, optional totals), and have one generic
`ITableReportWriter` render it as PDF. A new report is then one class plus one registration. The accountant's payroll
report keeps its own layout. Update CLAUDE.md's Reports section.

## 10. Split `SettingsForm` into one control per tab

- [ ] Done

**Problem:** `SettingsForm` is about 500 lines with three tabs that behave differently: General is saved as a whole,
while time-off types and holidays save on each change.

**Fix:** Extract `GeneralSettingsPage`, `TimeOffTypesPage`, and `HolidaysPage` user controls. Later, `TimeView` could
get the same treatment for its daily and weekly panels.

## 11. Cut down the payroll and lock-check queries (low priority)

- [ ] Done

**Problem:** A payroll calculation runs about 6 queries per employee, each on a new connection, because it also
recalculates the previous period for deferred overtime. Each time-entry edit calls `EnsureCanChangeAsync`, which loads
complete locked runs with all their statements just to check a date.

**Fix:** Add a lightweight lock query (for example, returning only the locked periods that overlap a range) for the
lock checks. Batch the payroll queries only if it ever feels slow.
