# Next

**State (2026-12-29):** v1.3.1, with everything in `docs/Improvements.md` except item 37, merged into `main` and pushed. All
tests pass here and on GitHub, and the installer builds. The database schema went from version 6 to 15.

**Waiting on the owner:**

- **37, pay rules:** needs an accountant. The owner put it off to a later session.

**Decided by the owner:** the payroll PDF is not to be encrypted or password protected (18). The monthly payday stays (36). The installer
doesn't need signing, because the app is only for the owner's company (22).

**Not checked yet:**

- The 1.3.1 MSI hasn't been installed over 1.3.0 yet.
- Display scaling above 100%, high contrast, the drop-down calendars, and a real mail program.
- A real USB drive as the second backups folder, and the lock with a file dialog or message box open.

**Tried on a copy of the real data (2026-12-29):** the upgrade from schema 6 to 14, and pay for every period, which matches the old
version exactly. Backing up, reopening and approving again, restoring, and adding and removing a password also worked. Schema 15 (the hours in a long week) was added after that trial.

**The owner installed 1.3.0 and says it works well.** 1.3.1 adds remembering window sizes, dividers, and column widths.

**Next step:** the owner installs 1.3.1 from `installer/bin/Release/WageTracker.msi`. After that, only item 37 is left in the backlog.
A small chore: `.github/workflows/test.yml` uses `actions/checkout@v4` and `actions/setup-dotnet@v4`, which GitHub warns run on an
outdated Node.js. Move them to newer versions.

**Keep in mind:** the GitHub repository is public, so keep real names and pay out of everything committed. `main` is the only branch.
