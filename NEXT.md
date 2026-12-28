# Next

**State (2026-12-28):** v1.2.3 plus, on branch `guided-path`: the fixes for items 12–17, the guided path (24, 29, 30), the
first-time setup wizard (25, 32), and the Add employee window (21, 33). All tests pass. The database schema went from version 6
to 9. The version number hasn't been raised, the installer hasn't been rebuilt, and the new build hasn't been opened against the
real database.

**Decided by the owner:** the home screen is good so far. The payroll PDF is not to be encrypted or password protected (18). The
monthly payday stays (36). Having an accountant confirm the pay rules (37) waits for a later session.

**Not checked yet:** the new screens at display scaling above 100% or in high contrast, picking a date from the drop-down calendar
in the Add employee window, and anything with the owner's real data. The email and folder buttons were tested with a stand-in, not
a real mail program.

**Read:** [docs/Improvements.md](docs/Improvements.md), items 26–28 and 31.

**Next step:** entering shifts (28, then the rest of 27: a faster way to enter shifts, "copy last week", and unpaid breaks), and
turning off the People buttons when no one is selected (26). Then the plain wording everywhere else (31): Past pay periods still
says "Finalize" where home says "Approve". After that, security (18–20) and CI (3).
