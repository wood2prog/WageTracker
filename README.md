<p align="center">
  <img src="docs/header.png" alt="WageTracker" width="640">
</p>

A Windows desktop app for tracking employee time and wages. It records hours worked and paid time off, calculates each pay period's payroll (including overtime, holidays, and vacation payouts), and produces a PDF report for your payroll accountant.

## Installing

Build `WageTracker.msi` as described under [For developers](#for-developers), then run it and follow the steps. It installs WageTracker in `Program Files` and adds Start menu and desktop shortcuts. The installer includes everything WageTracker needs, so .NET doesn't have to be installed. It needs Windows 10 or 11 (64-bit) and administrator rights.

To upgrade, run the newer `WageTracker.msi`. It replaces the old version. Uninstalling (Settings > Apps) removes only the program. Your database, reports, and backups are kept.

## Running from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download). From the repository folder:

```
dotnet run --project src/WageTracker.WinForms
```

Or build once with `dotnet build` and run `src\WageTracker.WinForms\bin\Debug\net10.0-windows\WageTracker.exe`.

## First-time setup

The first time WageTracker starts, it asks four things:

1. **How often you pay**: every week, every two weeks, or once a month. It shows which pay period you are in now.
2. **Payday**: the day of the month, from 1 to 28.
3. **Holidays**: tick the ones you give as paid days off. The six most common are already ticked.
4. **People**: add the people you pay, now or later.

The first three answers are saved together when you leave the holidays step. If you close setup before that, WageTracker exits and asks again next time.

**More options...** on the last step opens the settings, which start with the usual choices: overtime after 40 hours a week, paid time off counted toward it, no company name or logo on the report, and 10 days of backups.

What you enter belongs to your Windows account on this computer. Someone who signs in to Windows with another account gets their own empty WageTracker, so do payroll from one account.

If you have a backup, such as from an old computer, choose **I have a backup to restore...** on the first step instead.

Everything can be changed later from **Settings**.

## Using WageTracker

### This pay period

WageTracker opens on the pay period to work on now, with four steps:

1. **Enter hours**: everyone on one screen, with a column for each week. Type weekly totals, which save as you go, or click a week to enter someone's shifts. **Days off...** books vacation and other time off.
2. **Check and fix**: asks about anything unusual, such as missing hours, a week over 70 hours, $0 pay, or a vacation payout. Fix each one or say it's right. It also shows each person's pay and how it was worked out.
3. **Approve**: locks the hours and makes the PDF report. This is possible once the pay period is over.
4. **Send to accountant**: open the report, show it in its folder, or start an email, then choose **I've sent it**. Windows can't attach the file for you, so its folder opens next to the email.

If you spot a mistake after approving, reopen the pay period. A report you put off with **Send it later** is shown at the top until it's sent.

### People

Add and edit employees: name, hire date, last day (for someone who has left), birth date (optional), full-time or part-time, hourly rate or annual salary, overtime premium, vacation days per year, and whether hours are entered **daily** (each shift's start and end) or **weekly** (one total per week, such as from a timesheet). **Time-off hours...** sets an employee's own hours per day for each type of time off. Types left blank use the default from settings. **Delete...** removes someone added by mistake; anyone with hours, days off, or approved pay is kept, so give them a last day instead.

When you change someone's pay, overtime, or full-time status, **Pay changes start** sets the pay period it begins with. Earlier hours keep the old pay. Someone's last day can't be in a pay period that is already approved; reopen the period first if it is the latest one.

### Hours and days off

To see any week for one person, select them under **People** and click **Hours and days off...**. Weeks run Sunday through Saturday.

- **Time worked**: for employees entered daily, type each shift's start, end, and unpaid break into the week. A row is saved when you leave it. A shift can be at most 24 hours long, can't end in the future, and can't overlap another one.
  For employees entered weekly, type the week's total hours (such as `40` or `38:30`). Then click **Save hours** or press Enter; **Clear** removes it. The week must have started, and a week can have either shifts or a total, not both.
- **Days off**: book whole days of vacation, sick time, or other types you've added. Company holidays are credited automatically, so you never book them.

The header shows the week's hours, any company holidays, and how much vacation the employee has left this year.

### Past pay periods

This opens on the latest approved period. Choose a pay period to see each employee's pay statement: base pay, overtime, deferred overtime, vacation payout, and gross pay. Select an employee to see their hours week by week.

- An open period shows a **preview** that updates as time is entered.
- **Approve and make the report...** locks the period and writes the PDF report. It first lists anything worth checking, such as an hourly employee with no hours. After that, nothing dated inside the period can be changed. Periods must be approved in order, starting with the first one that has hours, and only after they have ended.
- **Reopen to make a change...** opens the latest approved period again so you can fix a mistake. Enter the reason, make the change, and approve it again. The new PDF is marked as a correction, and the first one is kept.
- **Mark as sent** or **Mark as not sent** corrects whether the report has gone to the accountant.
- **Create report** with **Payroll report** selected rewrites the PDF for an approved period, for example if the first copy was lost.

### Typing hours

Anywhere you enter hours, you can type decimal hours (`7.5`) or hours and minutes (`7:30`).

## How pay is calculated

- **Pay periods** are made of whole weeks. A monthly period holds the weeks whose Sunday falls in that month, so it can end a few days into the next month.
- **Payday** is the first payout day after the period ends.
- **Overtime** is worked out week by week, for hours over the weekly threshold. If your state requires it, settings can also count hours over a number in one day, for people whose shifts are entered. No hour is counted twice, and double time isn't figured. WageTracker warns you if someone's overtime pays less than time and a half. Salaried employees get overtime only if they are marked eligible, and it is paid in the following pay period.
- **Paid time off** (holidays, vacation, and other types you add) is only for full-time employees. Part-time employees are paid for hours worked plus overtime.
- **Unused vacation** is paid out in the last pay period of the year, carried over, or lost, as chosen in settings. Someone who leaves is always paid for theirs in their final pay period.

## Where your data is kept

| What | Where |
| --- | --- |
| Database | `%LOCALAPPDATA%\WageTracker\wagetracker.db` |
| Payroll reports (PDF) | `Documents\WageTracker Reports` |
| Backups | `Documents\WageTracker Backups` |
| Window sizes, dividers, and column widths | `%LOCALAPPDATA%\WageTracker\layout.json` (delete it to go back to the usual layout) |

The database is kept outside OneDrive on purpose, because file syncing can corrupt a database while it is open.

**Backups** are made automatically when WageTracker closes and before a pay period is approved or reopened, if anything has changed. **File > Back up now** makes one at any time. Each one is named `WageTracker yyyy-MM-dd HH-mm-ss`, ending in `.db`, or in `.wtbackup` if it needs a password. The last backup of each day is kept for the number of days set in settings, along with one for each of the last 8 weeks and 12 months. Before an upgrade changes the database, a copy is also saved next to it.

**Settings > Backups** chooses another folder, and a second one that gets a copy of each backup. Put the second one on a USB drive or another computer, so a lost or broken computer doesn't take the backups with it.

**File > Restore from a backup...** puts everything back the way it was when a backup was made. What it replaces is kept in the usual backups folder.

The reports and backups folders can be opened from the **File** menu.

## Password

WageTracker works without a password, but then anyone who uses your Windows account can open it, and anyone with a copy of a backup can read it. **Settings > Security** adds one:

- The database and its backups are encrypted. The PDF reports aren't, so your accountant can open them.
- You get a **recovery code**, shown once. Write it down and keep it away from the computer. If you lose both the password and the code, nobody can open your records.
- WageTracker asks for the password when it opens and after 15 minutes without use, which you can change. **File > Lock now** locks it right away.
- A backup opens with the password or recovery code that was in use when it was made. If someone may have learned your password, remove it and add a new one instead of only changing it, which also changes the encryption key.

**File > Change history** lists what was changed, when, and by which Windows user.

## For developers

- Build: `dotnet build`
- Test: `dotnet test`
- Build the installer: `dotnet build installer -c Release`. This publishes a self-contained copy of the app and writes `installer\bin\Release\WageTracker.msi`. Before releasing, raise `<Version>` in `src/WageTracker.WinForms/WageTracker.WinForms.csproj`, because upgrades compare the first three parts of the version.
- Sign it: Windows warns about an unknown publisher unless the installer is signed. With a code-signing certificate in the Windows certificate store and `signtool.exe` from the Windows SDK, add `-p:SigningThumbprint=<thumbprint>` to the installer command. This signs the app and the MSI. If `signtool.exe` isn't on the PATH, also add `-p:SignTool="<full path>"`.

The solution (`WageTracker.slnx`) is layered, and each layer depends only on the ones beneath it:

| Project | Role |
| --- | --- |
| `src/WageTracker.Domain` | Entities and business rules. It is the source of truth for all pay rules. |
| `src/WageTracker.Application` | Use-case services that the UI calls, taking and returning DTOs. |
| `src/WageTracker.Infrastructure` | SQLite storage, the QuestPDF report writer, backups, and encryption. |
| `src/WageTracker.WinForms` | The desktop UI and the app's startup code. |

Each project has a matching test project under `tests/`. [CLAUDE.md](CLAUDE.md) has the detailed conventions and the full list of business rules, and [Specs.txt](Specs.txt) has the original requirements.
