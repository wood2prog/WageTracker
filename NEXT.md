# Next

**State (2026-12-28):** v1.2.3 plus everything in `docs/Improvements.md` except items 22 and 37, on branch `guided-path`. Nothing is
pushed. All tests pass and the installer builds. The database schema went from version 6 to 14.

**Waiting on the owner:**

- **22, signing:** needs a code-signing certificate. The installer build signs when given one (README, For developers), but that step has
  never been run.
- **37, pay rules:** needs an accountant. The owner put it off to a later session.

**Decided by the owner:** the payroll PDF is not to be encrypted or password protected (18). The monthly payday stays (36).

**Not checked yet:**

- The new build hasn't been opened against the real database, and the new MSI hasn't been installed. The first start upgrades the
  database and saves a copy next to it first.
- Display scaling above 100%, high contrast, the drop-down calendars, and a real mail program.
- A real USB drive as the second backups folder, and the lock with a file dialog or message box open.
- The GitHub Actions workflow has never run, because nothing has been pushed.

**Next step:** try the build with a copy of the real data, raise `<Version>` in the WinForms csproj, build the installer, and merge
`guided-path` into `main`.
