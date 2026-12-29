# Improvements backlog

Items 1–11 come from the structure review on 2026-10-07. Items 12–37 come from the bug, security, and ease-of-use review on
2026-12-28. Check an item off when it's done, and note anything decided along the way under it.

Everything is done or decided.

# Review of 2026-12-28

"Reproduced" means it was run against a temporary database with made-up employees. The rest was found by reading the
code or looking at the screens.

## Wrong pay or lost data

- [x] **12. Leaving in a locked period loses the final payout.** Reproduced: a salaried employee's last day was set inside an
  already finalized week. The app accepted it, then left them out of the next period, so $375 of deferred overtime and all
  unused vacation were never paid. `EmployeeService.UpdateAsync` has no locked-period check. *Fix:* pay the final
  settlement in the next open period, or refuse the date and explain.
  *Done 2026-12-28:* A last day in a finalized period is refused, and so is one that leaves hours or days off after it unpaid. To use an earlier last day, reopen the period (14). A last day that was already settled can't be changed; someone who comes back is added again.
- [x] **13. Finalizing the newest period first strands older ones.** Reproduced: with nothing finalized yet, any ended period
  can be finalized, and earlier weeks with hours can then never be. *Fix:* start at the first period that has hours, or
  have setup ask for the first pay period.
  *Done 2026-12-28:* The first period finalized must be the earliest one with hours. After that, hours can't be entered before it.
- [x] **14. A finalized period can't be corrected, and nothing warns first.** Reproduced: an hourly employee with no hours
  was finalized at $0 with no warning. *Fix:* check for missing hours, $0 rates, and unusual totals before finalizing. Allow
  the latest period to be reopened, with a reason recorded.
  *Done 2026-12-28:* Finalizing first lists missing hours, $0 pay, weeks over 60 hours, and vacation payouts. **Reopen to correct** opens the latest finalized period again. The reason and the old total are kept in `payroll_reopenings`, and the new PDF is a separate file marked as a correction. A period can't be reopened after the pay schedule changes.
- [x] **15. A pay change rewrites hours already worked.** Reproduced: raising $20 to $25 today changed last week's unfinalized
  pay from $800 to $1,000. Changing full-time or part-time status and time-off hours works the same way. *Fix:* give pay
  rates a "starting on" date.
  *Done 2026-12-28:* Full-time or part-time, pay, and overtime premium have a starting day, which is the current pay period unless another is chosen. A pay period is always paid at one rate, so a change starts with a period, not in the middle of one. Changes to hours per day off, the overtime threshold, and other settings still apply to every period that isn't approved, and the settings page says so.
- [x] **16. Backups can push out all the good copies.** Reproduced: opening and closing the app 10 times in a day deleted
  every older backup. The same would happen after a damaged or empty database. *Fix:* skip unchanged backups, keep a daily,
  weekly, and monthly set, and run `PRAGMA integrity_check` before pruning. Also back up before a migration and before
  finalizing, since a crash or forced shutdown skips the backup on exit.
  *Done 2026-12-28:* Unchanged backups are skipped. The setting now counts days, and the last backup of each of 8 weeks and 12 months is kept too. A copy that fails `PRAGMA integrity_check` is discarded and nothing is pruned. Backups are also made before finalizing and reopening, and a copy is saved next to the database before an upgrade.
- [x] **17. A failed report still locks the period.** Reproduced: a damaged PNG was accepted as the logo, then finalizing
  locked the period and failed to write the PDF. The logo is stored in the run, so that report can never be made, even after
  removing the logo. The screen also keeps showing the period as open. *Fix:* decode the logo when it's chosen, create the
  PDF before locking, and always reload.
  *Done 2026-12-28:* The PDF is written before the period locks, damaged logos are refused when chosen, and a damaged logo already stored with a finalized period is left off its report.

## Security and privacy

- [x] **18. Backups are unencrypted, in Documents.** They hold names, birth dates, and pay. Where OneDrive syncs
  Documents, they go to the cloud. *Fix:* encrypt backups with a password the owner can recover from, and let the user choose the folder. Keep one copy off the computer, because the default folder is
  on the same disk when OneDrive is off.
  *Decided 2026-12-28:* the owner doesn't want the payroll PDF encrypted or password protected. This item is only about backups and where files go.
  *Done 2026-12-28:* With a password (19), backups are encrypted too, including the ones made before it was added. Without one they stay readable, and Settings > Security says so. Settings > Backups chooses the folder and a second one, such as a USB drive, that gets a copy of each backup. If a folder isn't available, the app says so and still backs up to the usual one. The PDF reports are never encrypted.
- [x] **19. There is no sign-in, and the database isn't encrypted.** Anyone using the Windows account can see and change all
  pay. *Fix:* add an app password with an automatic lock, and encrypt the database (SQLCipher, or a key protected by Windows).
  A password screen without encryption only hides the data. Until then, recommend a separate Windows account and BitLocker.
  *Done 2026-12-28:* An optional password encrypts the database (SQLite3 Multiple Ciphers). The home screen offers it once, and Settings > Security adds, changes, or removes it. A recovery code, shown once, also opens it, and without either one the records can't be read. WageTracker locks after 15 minutes without use, which can be changed. Changing the password doesn't change the key inside, so someone who has both an old backup and its old password could work out the key; removing the password and adding it again makes a new one.
- [x] **20. There is no history of changes.** Edits to hours, pay, and settings leave no trace. *Fix:* add an append-only log
  of what changed, when, from what, to what, and by which Windows user.
  *Done 2026-12-28:* File > Change history. Every repository is wrapped in one that records what a write changed, with the time and Windows user. The table refuses edits and deletions, though someone who can open the database file with other tools could still replace the whole file; a password (19) is what prevents that. Changes made before this update aren't in it.
- [x] **21. Birth date is required but never used.** The form also fills in a date 30 years ago, so a made-up one is easily
  saved. *Fix:* remove it or make it optional and blank.
  *Done 2026-12-28:* Optional and blank. Dates already saved are kept, including any made up by the old form; clear the box to remove one.
- [x] **22. The installer isn't signed.** Windows shows an unknown-publisher warning. *Fix:* sign the exe and MSI.
  *2026-12-28:* The installer build signs the app and the MSI when it is given a certificate (see the README).
  *Decided 2026-12-29:* not needed, because WageTracker is only for the owner's company. Windows will say "Unknown publisher" when it
  is installed. The signing step stays in the installer build, but has never been run with a certificate.
- [x] **23. Each Windows user gets a separate, empty database.** The app installs for everyone, but its data is per user, so a
  second person sees a blank app. *Fix:* explain it at setup, or support a shared location with sign-in. Also allow only
  one running copy.
  *Done 2026-12-28:* Setup says that the records belong to this Windows account and that another account gets its own. Only one copy of the app can have a database open. Sharing one database between accounts isn't supported.

## Ease of use

- [x] **24. Add the guided path as the home screen.** Enter hours → Check and fix → Approve → Send. It opens on the oldest
  unfinished period and shows the one next action. Mockup, approved by the owner on 2026-12-28: [guided-path.html](mockups/guided-path.html). The current tabs
  move behind People, Past pay periods, and Settings.
  *Done 2026-12-28:* Built as in the mockup. The Time tab is now a window opened from a person or a week. Answers to checks are saved, and a check comes back if its figures change. Before anything is entered, payroll starts with the last ended period, and the current one is offered instead.
- [x] **25. First-time setup hides its own save button.** The window opens with only **Close** visible; **Save and continue** is
  below the scroll. *Fix:* use a short wizard: how often you pay, payday, holidays, first employee. Move overtime, logo, and
  backups to "More options" with their defaults.
  *Done 2026-12-28:* Built as `Setup/SetupForm`. The two-week schedule asks which two weeks you are in now instead of for a starting Sunday. More options opens the settings page.
- [x] **26. A new user lands on an empty table.** Nothing says to add an employee, and Edit and Add entry do nothing when
  there's no one to act on. *Fix:* show what to do on empty screens, and disable buttons that can't work.
  *2026-12-28:* The home screen now asks a new user to add people. **Still open:** buttons under People that do nothing with no one selected.
  *Done 2026-12-28:* Buttons are off while nothing they work on is selected, and an empty People page says what to do.
- [x] **27. Entering hours is slow.** Weekly totals are one person at a time, and shifts are one dialog each. *Fix:* one grid
  for the whole team, plus "copy last week" and unpaid breaks.
  *2026-12-28:* Weekly totals are typed in one grid for the team. **Still open:** a faster way to enter shifts, "copy last week", and unpaid breaks.
  *Done 2026-12-28:* Shifts are typed into a grid of the week and save row by row, with an unpaid break in minutes. Copy last week works for one person or everyone; it fills in only empty weeks and leaves out days off, holidays, and days to come.
- [x] **28. Add entry's suggested times often fail.** It suggests 8:00–4:00 today, which is refused before 4 PM as in the
  future. After that day is saved, it suggests it again and is refused as an overlap. *Fix:* suggest the next empty day, and
  use one date with start and end times.
  *Done 2026-12-28:* It suggests the first workday without a shift at the person's usual times, ending now if the shift isn't over.
- [x] **29. The Payroll tab opens on a period that can't be finalized.** It shows the current one with Finalize enabled, and
  refuses only after the user confirms. *Fix:* open the next period due and say when it will be ready.
  *Done 2026-12-28:* The home screen does this. Past pay periods opens on the latest finalized period, and Finalize is off until a period has ended.
- [x] **30. There is no send step.** The app only saves a PDF. *Fix:* add "Start an email", "Show in folder", and "Mark as sent",
  and show periods that are finalized but not sent.
  *Done 2026-12-28:* Periods finalized before this count as sent. A mail link can't carry an attachment, so the report's folder opens next to the email.
- [x] **31. The wording assumes payroll knowledge.** Finalize → Approve, Gross pay → Pay before taxes, Deferred OT → Overtime
  paid next time, Overtime premium 50% → Time and a half. Explain each amount with "Show the math". Write dates in messages
  as Dec 20, not 2026-12-20.
  *2026-12-28:* The home screen uses the plain wording and explains each amount. **Still open:** Past pay periods, the settings, the employee dialog, the PDF, and the error messages. "Finalize" and "Approve" are the same thing under two names until then.
  *Done 2026-12-28:* The remaining screens, reports, and messages use the same wording. The code still says finalize and lock.
- [x] **32. The holiday calendar starts empty.** Full-time employees get no holiday pay until each one is built by hand.
  *Fix:* offer a checklist of common holidays in setup.
  *Done 2026-12-28:* Setup offers 13, with the six most common ticked. The day after Thanksgiving isn't offered, because no holiday rule gives it in every year. Someone already set up can use **Add common holidays** in Settings.
- [x] **33. Employee defaults cause mistakes.** Pay starts at $0.00 and saves that way. Hire date starts as today, so last
  week's hours are refused. There is no way to delete an employee added by mistake.
  *Done 2026-12-28:* Pay of zero is refused, the hire date starts blank and has to be chosen, and People has a Delete button for anyone with nothing recorded.
- [x] **34. Year-end vacation payout is a surprise.** The period with Dec 31 adds every unused vacation day to gross pay with no
  notice. *Fix:* explain it in the check step, and make it a setting, since many companies carry days over.
  *2026-12-28:* The check step explains it. **Still open:** the setting.
  *Done 2026-12-28:* Settings has **Vacation left at year end**: paid out (as before), carried over, or lost. Someone who leaves is always paid for theirs. The days carried are stored on the statement that closes the year, so reopening that period takes them back.
- [x] **35. Restoring a backup means renaming files by hand.** *Fix:* add Restore from backup in the app.
  *Done 2026-12-28:* File > Restore from a backup lists the backups or takes any file. It is also offered in first-time setup, on the unlock window, and when the database can't be read. The backup is checked first, and what it replaces is kept in the backups folder and never pruned.

## Decisions to make first

- [x] **36. Weekly pay with a monthly payday.** Every schedule pays on one day of the month, so "every week" still means one
  payday a month. Most weekly payrolls need a weekday, such as the Friday after the week ends.
  *Decided 2026-12-28:* the monthly payday is right for this company. No change.
- [x] **37. Have an accountant confirm the pay rules.** In particular: paying salaried overtime a period late, allowing an
  overtime premium under 50%, and states with daily overtime, which the app doesn't calculate. Overnight shifts across a
  daylight-saving change are also off by an hour. *2026-12-28:* the owner put this off to a later session.
  *Decided 2026-12-29:* by the owner, not yet checked by an accountant. The company is in Pennsylvania, so only hours over 40 a week
  count; daily overtime is now a setting that is off by default. Salaried overtime is paid once someone reports it, a period later, as
  before. Overtime under time and a half gives a warning. Unused vacation is paid at year end. Clock changes don't matter while hours
  are entered as weekly totals, so that isn't fixed. The monthly payday stays.

# Structure review of 2026-10-07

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

- [x] Done

`Directory.Build.props`, `tests/Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, and `.github/workflows/test.yml`. Warnings
are errors, except package security advisories. The workflow first runs when the branch is pushed.

**Problem:** `TargetFramework`, `Nullable`, and `ImplicitUsings` are repeated in all 8 csproj files, and the four test
packages are pinned separately in 4 test projects. There's no `.editorconfig` and no CI.

**Fix:** Add `Directory.Build.props` (shared properties, `TreatWarningsAsErrors`), `Directory.Packages.props` (central
package versions), an `.editorconfig`, and a GitHub Actions workflow that runs `dotnet test` on `windows-latest`.
Doing this before the refactors below gives them a safety net. Update CLAUDE.md.

## 4. Move business rules out of the UI and use one clock

- [x] Done

*Done 2026-12-28:* `EmployeeDto.GetsTimeOff` and `TimeOffService.ListBookableTypesAsync` carry the rules, and every page gets `IClock`.

**Problem:** `TimeView` repeats rules that live in the domain:

- `OnBookDayOff` decides who can book time off (`EmploymentType != FullTime`) and which types are bookable
  (`Kind != Holiday && !IsArchived`).
- `LoadWeekAsync` checks `FullTime` again.

These belong to `Employee.GetsCompensatedTimeOff` and `Employee.BookTimeOff`. The UI also calls `DateTime.Today` in
about a dozen places while the services use `IClock`.

**Fix:** Add `GetsCompensatedTimeOff` to `EmployeeDto`, add `TimeOffService.ListBookableTypesAsync()`, and give the UI
"today" from the same `IClock` (for example through DI) so the smoke tests can control it.

## 5. Use one API for general settings

- [x] Done

*Done 2026-12-28:* Only `InitializeAsync` (setup) and `SaveGeneralAsync` (the settings page) are left.

**Problem:** `SettingsService` has two ways to change general settings. The UI uses only `SaveGeneralAsync` and
`InitializeAsync(GeneralSettingsInput)`. The per-field setters (`ChangeScheduleAsync`, `SetPayoutDayOfMonthAsync`,
`SetOvertimeThresholdHoursAsync`, `SetTimeOffCountsTowardOvertimeAsync`, `SetCompanyNameAsync`, `SetCompanyLogoAsync`,
`SetBackupsToKeepAsync`) and `InitializeAsync(ScheduleInput, int)` are called only from tests or not at all.

**Fix:** Remove them and move their tests onto the whole-page path.

## 6. Remove dead code and make DTO files consistent

- [x] Done

*Done 2026-12-28:* `PayrollRunStatus` is gone: a run is always locked, and `PayrollRun.Lock` makes one. The database column stays.

- `PayrollRunStatus.Open` is never saved; runs are written only when locked. Decide whether to drop it.
- `IPayrollRunRepository.GetByPeriodStartAsync` has no caller outside tests.
- `TimeEntryService.cs` declares `TimeEntryDto` and `WeeklyHoursDto` inline. Move them to `TimeTrackingDtos.cs`, as the
  other areas do.

## 7. Split company and app preferences out of `PayrollSettings`

- [x] Done

*Done 2026-12-28:* `CompanyProfile` is in the domain and `AppPreferences` in Application, each with its own table and repository.

**Problem:** `PayrollSettings` holds the company name, logo, and backup count, which have nothing to do with payroll.
Settings are saved as one record, so adding a holiday rewrites the logo blob and deletes and reinserts the whole
holiday calendar. `TimeOffCountsTowardOvertime` is the only property with a public setter.

**Fix:** Move the name and logo to a `CompanyProfile` and the backup count to an app-preferences object, each with its
own repository. They can stay in the same table, or move to new ones through a migration. Replace the public setter
with a method. Item 1's snapshot reads the company details from the new place.

## 8. Bundle the inputs to `PayStatement.Calculate`

- [x] Done

*Done 2026-12-28:* As described.

**Problem:** `Calculate` takes 7 parameters, and `weeklyTotals` was added as an optional parameter after `previous`.
The next input (bonuses, deductions, reimbursements) will make this worse.

**Fix:** Introduce a record such as `PayInputs(Entries, WeeklyTotals, TimeOff, Previous)` and make every field required.

## 9. Build tabular reports from one format-neutral model

- [x] Done

*Done 2026-12-28:* As described. The two hours reports are now one class each.

**Problem:** Each new tabular report needs a new `IPeriodReport` class, a new method on `IHoursReportWriter`, and a
matching method in `PdfHoursReportWriter`.

**Fix:** Have Application build a `ReportTable` (title, columns, rows, optional totals), and have one generic
`ITableReportWriter` render it as PDF. A new report is then one class plus one registration. The accountant's payroll
report keeps its own layout. Update CLAUDE.md's Reports section.

## 10. Split `SettingsForm` into one control per tab

- [x] Done

*Done 2026-12-28:* Also a `BackupsPage`. `TimeView`'s shifts are now their own control, `ShiftGrid`.

**Problem:** `SettingsForm` is about 500 lines with three tabs that behave differently: General is saved as a whole,
while time-off types and holidays save on each change.

**Fix:** Extract `GeneralSettingsPage`, `TimeOffTypesPage`, and `HolidaysPage` user controls. Later, `TimeView` could
get the same treatment for its daily and weekly panels.

## 11. Cut down the payroll and lock-check queries (low priority)

- [x] Done

*Done 2026-12-28:* `ListLockedPeriodsAsync` and `GetLatestLockedPeriodAsync` read only the periods. The payroll queries weren't batched, since nothing feels slow.

**Problem:** A payroll calculation runs about 6 queries per employee, each on a new connection, because it also
recalculates the previous period for deferred overtime. Each time-entry edit calls `EnsureCanChangeAsync`, which loads
complete locked runs with all their statements just to check a date.

**Fix:** Add a lightweight lock query (for example, returning only the locked periods that overlap a range) for the
lock checks. Batch the payroll queries only if it ever feels slow.
