# Next

**State (2026-12-28):** v1.2.3 plus the fixes for items 12–17 (branch `pay-and-backup-fixes`) and the guided path, items 24,
29, and 30 (branch `guided-path`, built on top of it). All 260 tests pass. The database schema went from version 6 to 8.
The version number hasn't been raised, the installer hasn't been rebuilt, and the new build hasn't been opened against the
real database.

**Decided by the owner:** the guided path mockup is the design to build. The monthly payday stays (item 36). Having an
accountant confirm the pay rules (item 37) waits for a later session.

**Not checked yet:** the home screen at display scaling above 100%, in high contrast, and with the owner's real data. The
email and folder buttons were tested with a stand-in, not a real mail program.

**Read:** [docs/Improvements.md](docs/Improvements.md), items 25–28 and 31.

**Next step:** ask the owner what they think of the home screen, then replace first-time setup with a short wizard (25):
how often you pay, payday, holidays (32), first employee.
