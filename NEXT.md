# Next

**State (2026-12-28):** v1.2.3 plus, on branch `guided-path`: the fixes for items 12–17, the guided path (24, 29, 30), and the
first-time setup wizard (25, 32). All tests pass. The database schema went from version 6 to 8. The version number hasn't been
raised, the installer hasn't been rebuilt, and the new build hasn't been opened against the real database.

**Decided by the owner:** the home screen is good so far. The payroll PDF is not to be encrypted or password protected (18). The
monthly payday stays (36). Having an accountant confirm the pay rules (37) waits for a later session.

**Not checked yet:** the home screen and the wizard at display scaling above 100% or in high contrast, and anything with the
owner's real data. The email and folder buttons were tested with a stand-in, not a real mail program.

**Read:** [docs/Improvements.md](docs/Improvements.md), items 21, 26–28, 31, and 33.

**Next step:** fix the Add employee dialog, which the wizard now leads straight into (33, 21): refuse $0 pay, don't start the hire
date as today, make the birth date optional or drop it, and allow deleting someone added by mistake. Then 26–28.
