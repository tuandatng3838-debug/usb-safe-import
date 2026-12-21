# Architecture map and local verification entry point

## Goal and progress

- Completed: a concise root architecture map describes current modules, dependencies, runtime flows and relevant boundaries.
- Completed: `tools/Run.ps1` provides a single PowerShell entry point for app build, affected tests, selection plan, combined verification and full verification.
- Completed: project AGENTS, README and lookup tree point to the entry point. Global instructions cover architecture-first discovery, the documented runner, full-suite triggers, the three-attempt repair limit and existing project handoffs.

## Checkout and changes

Tested `D:\ai_located\projectUSB`, `main`, base `07b64fc0f32035605401acaf88ad9ea42958741e`, with local SDK 10.0.400 and existing uncommitted work preserved.

New files: `ARCHITECTURE.md`, `tools/Run.ps1`, and this handoff. Updated project files: `AGENTS.md`, `UsbGuard/README.md`, and `docs/WORK-TREE.md`. The user-level `C:\Users\zbook\.codex\AGENTS.md` was updated for general rules; the workspace rules remain applicable.

`Run.ps1` uses the existing Release build command and delegates all test selection and PASS caching to `Test-Affected.ps1`. `full` builds the app and forces the entire automated suite; `verify` builds and uses affected tests. Windows CI retains its full-suite workflow.

## Verification

| Command | Result |
| --- | --- |
| `pwsh -NoProfile -File projectUSB/tools/Run.ps1 plan` from workspace root | Cached PASS 76; no affected tests |
| `pwsh -NoProfile -File projectUSB/tools/Run.ps1 test` from workspace root | Cached PASS 76; no tests launched |
| `pwsh -NoProfile -File tools/Run.ps1 verify` | Release app and Worker build exit 0, 0 warnings/errors; 76 cached tests reused |
| `pwsh -NoProfile -File tools/Run.ps1 full` | Release build exit 0, 0 warnings/errors; 76/76 fresh tests PASS |

Architecture module names and relationships were checked against the current source and project files. No Windows Lab or UI acceptance claims follow from these automated checks.

## Next step

Use `ARCHITECTURE.md` for relevant module context, `docs/WORK-TREE.md` to find task-specific files, and `tools/Run.ps1` for local builds and tests. Maintain the architecture map when project dependencies or runtime boundaries change.
