# Next

**State (2026-12-29):** v1.4.1. Everything in `docs/Improvements.md` is done or decided. All
tests pass and the installer builds. The database schema went from version 6 to 16.

**Decided by the owner:** the payroll PDF is not to be encrypted or password protected (18). The monthly payday stays (36). The installer
doesn't need signing, because the app is only for the owner's company (22). The owner answered the pay-rule questions (37) without an accountant.

**Not checked yet:**

- The 1.4.1 MSI hasn't been installed yet.
- Display scaling above 100%, high contrast, the drop-down calendars, and a real mail program.
- The UI test `Weekly_hours_are_entered_as_one_total_for_one_person` failed once with "A generic error occurred in GDI+" while drawing,
  then passed in the next four runs. The cause isn't known.
- A real USB drive as the second backups folder, and the lock with a file dialog or message box open.

**Tried on a copy of the real data (2026-12-29):** the upgrade from schema 6 to 14, and pay for every period, which matches the old
version exactly. Backing up, reopening and approving again, restoring, and adding and removing a password also worked. Schema 15 (the hours in a long week) was added after that trial.

**The owner installed 1.3.0 and says it works well.** 1.3.1 adds remembering window sizes, dividers, and column widths.

1.4.0 adds optional daily overtime, off by default, and a warning for overtime under time and a half.

1.4.1 adds an About item at the right end of the menu bar, which shows the version.

**Next step:** the owner installs 1.4.1 from `installer/bin/Release/WageTracker.msi`. The backlog is empty. Two known limits: every schedule
pays on one day of the month, and an overnight shift across a clock change is off by an hour.

**Keep in mind:** the GitHub repository is public, so keep real names and pay out of everything committed. `main` is the only branch.
