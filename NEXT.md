# Next

**State (2026-12-29):** v1.2.3 plus everything in `docs/Improvements.md` except item 37, on branch `guided-path`. Nothing is
pushed. All tests pass and the installer builds. The database schema went from version 6 to 14.

**Waiting on the owner:**

- **37, pay rules:** needs an accountant. The owner put it off to a later session.

**Decided by the owner:** the payroll PDF is not to be encrypted or password protected (18). The monthly payday stays (36). The installer
doesn't need signing, because the app is only for the owner's company (22).

**Not checked yet:**

- The new MSI hasn't been installed. The first start upgrades the database and saves a copy next to it first.
- Display scaling above 100%, high contrast, the drop-down calendars, and a real mail program.
- A real USB drive as the second backups folder, and the lock with a file dialog or message box open.
- The GitHub Actions workflow has never run, because nothing has been pushed.

**Tried on a copy of the real data (2026-12-29):** the upgrade from schema 6 to 14, and pay for every period, which matches the old
version exactly. Backing up, reopening and approving again, restoring, and adding and removing a password also worked. Two things to improve:
the 60-hour check asks about ordinary weeks at this company, and with many checks the pay table under them shows only one person.

**Next step:** ask the owner about those two, then raise `<Version>` in the WinForms csproj, build and install the MSI, and merge
`guided-path` into `main`.
