# Next

**State (2026-12-28):** v1.2.3 plus fixes for items 12–17 (wrong pay or lost data), on branch `pay-and-backup-fixes`. All 244 tests pass. The
database schema went from version 6 to 7. The version number hasn't been raised, and the new build hasn't been opened
against the real database.

**Decided by the owner:** the guided path mockup is the design to build. The monthly payday stays (item 36). Having an
accountant confirm the pay rules (item 37) waits for a later session.

**Read:** [docs/Improvements.md](docs/Improvements.md), items 24–35, and
[docs/mockups/guided-path.html](docs/mockups/guided-path.html).

**Next step:** build the guided path (24), starting with the home screen and the Check and fix step.
`PayrollService.CheckAsync` already returns the warnings that step needs, as plain sentences; it will need to say which
employee and week each one is about so the screen can link to it.
