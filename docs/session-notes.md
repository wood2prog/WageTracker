# Session notes

## 2026-12-29: Version 1.4.1, About window

- `AboutForm` shows the version, read from the assembly so it follows `<Version>` in the csproj. It opens from About at the right end of the menu bar.

## 2026-12-29: Version 1.4.0, daily overtime and a low-rate warning (item 37)

- The owner answered the pay-rule questions. The answers are under item 37.
- A week's overtime is the larger of its daily and weekly overtime. That equals not counting daily overtime hours toward the 40 again.
- Hiding one note in a `DialogForm` moved every field after it into the wrong column, so the overtime note changes its text instead.

## 2026-12-29: Version 1.3.1 remembers the layout

- The owner installed 1.3.0 and it works. Dividers went back to their usual place each time a window opened.
- `Common/SavedLayout` keeps window sizes, dividers, and column widths in `layout.json`, not the database, so they don't change backups or restore with them.

## 2026-12-29: Version 1.3.0, after a trial with a copy of the real data

- The upgrade worked and pay for every period matched 1.2.3.
- The long-week question starts at 70 hours instead of 60, because weeks over 60 are ordinary here. Settings > General changes it. It is in `AppPreferences`, since it doesn't affect pay.
- The check step shows its questions next to the pay table, and the main window can't be made smaller than 860 × 680.
- Signing the installer was decided against (22).

## 2026-12-28: Password, encrypted backups, restore, and signing step (items 18, 19, 23, 35, part of 22)

- SQLite now comes from `SQLite3MC.PCLRaw.bundle`. Its online backup refuses to copy between plain and encrypted databases, and two such copies of the same data differ, so backups copy the file itself under a write lock. That keeps the "skip if unchanged" check working.
- The key is random and sealed with the password and the recovery code. Changing the password keeps the key; removing and adding the password replaces it.
- When a password is added, existing backups are encrypted too. Files that can't be, and folders that aren't plugged in, are listed for the user.
- Migration 14 adds the backup folders, the lock time, and the declined offer to `app_preferences`.
- `.gitignore` skips folders named `Backup*`, so the restore window is in `Restoring/`.
- The new screens were checked as images at 100% scaling.

## 2026-12-28: Shift grid, plain wording, structure backlog, and change history (items 4–11, 20, 26–28, 31, 34)

- What changed for each item is noted under it in `docs/Improvements.md`.
- Migrations 10–13 add the company profile and app preferences tables, unpaid breaks, the unused vacation setting, and `change_log`.

## 2026-12-28: Fixed the Add employee window (items 21 and 33)

- The hire date, last day, and birth date start blank (`OptionalDatePicker`). The birth date was kept as optional, not dropped, because the spec lists it.
- Pay of zero is refused for new people and pay changes. Someone already saved with none can still be edited, and the check step still points them out.
- Delete is refused once there are hours, days off, or finalized pay.
- Migration 9 makes `employees.birth_date` optional, keeping the saved dates.
- The blank window was checked as an image at 100% scaling. Ticking the date boxes by mouse and keyboard was tested; picking from the drop-down calendar wasn't.

## 2026-12-28: Built the first-time setup wizard (items 25 and 32)

- `Setup/SetupForm` replaced the first-time mode of `SettingsForm`, which was removed along with `InitializeAsync(GeneralSettingsInput)`.
- The settings are saved once, when the holidays step is left, so stopping early leaves nothing behind.
- `PathBar` now takes its step titles, so setup and the guided path share it.
- The owner is happy with the home screen so far, and doesn't want the payroll PDF encrypted or password protected.
- The screens were checked as images at 100% scaling, though not every step for every schedule.

## 2026-12-28: Built the guided path (items 24, 29, and 30)

- The home screen is `Home/HomeView` with four step pages. `PayrollService.GetPathAsync` decides which period it shows.
- The tabs became pages behind buttons, and the Time tab became a window (`TimeForm`).
- Migration 8 adds `payroll_runs.sent_at` and `payroll_check_answers`. Periods finalized earlier count as sent.
- Checks never block `FinalizeAsync`; only the guided path makes the user answer them first.
- Missing hours are pointed out only once the week is over.
- The screens were checked as images at 100% scaling with made-up people, for a weekly and a monthly schedule.

## 2026-12-28: Fixed wrong pay and lost data (items 12–17)

- What changed for each item is noted under it in `docs/Improvements.md`.
- Chose to refuse a last day in a finalized period, with reopening as the way around it, rather than paying a leaver in a
  later period. That keeps one rule: final pay belongs to the period with the last day.
- Chose one rate per pay period, so a pay change starts with a period. A statement stores a single rate.
- Migration 7 adds `employee_past_pay_terms` and `payroll_reopenings`.
- The owner approved the guided path mockup and kept the monthly payday.

## 2026-12-28: Bug, security, and ease-of-use review

- Added items 12–37 to `docs/Improvements.md`. Items 12–17 were reproduced against a temporary database.
- Added a clickable mockup of the guided path, `docs/mockups/guided-path.html`.
- No NuGet packages had known vulnerabilities, and SQL values are passed as parameters.
- No app code was changed.
