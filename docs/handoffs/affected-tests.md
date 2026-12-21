# Incremental local test runner

## Goal and progress

- Completed: persist successful xUnit results from TRX output and reuse them while their input fingerprints match.
- Completed: select affected test classes through source-file dependencies, including transitive references and inheritance, using one filtered `dotnet test` call.
- Completed: invalidate affected results before execution, preserve verified unaffected groups, and fall back to a full suite for shared or uncertain inputs.
- Completed: document the local runner and its full-suite option. The Windows CI workflow still runs the full test suite.

## Checkout and changes

Tested `D:\ai_located\projectUSB`, `main`, base commit `07b64fc0f32035605401acaf88ad9ea42958741e`, with the existing `global.json` selecting .NET SDK 10.0.400. The runner uses PowerShell 7 and Release test artifacts isolated from application build outputs.

Task changes are `tools/Test-Affected.ps1`, `UsbGuard/README.md`, `AGENTS.md`, `docs/WORK-TREE.md`, and this handoff. The existing local changes to `global.json`, project plans, and other AGENTS guidance were preserved.

The cache is local and ignored by Git at `TestResults/affected-tests/pass-cache.json`. It records individual PASS names and a fingerprint per test class; it is not evidence for another checkout or environment. Source dependencies are conservatively determined at file level from C# syntax. Shared configuration, resources, unmapped application source, and unsupported project dependencies widen selection. Reserve a forced full-suite run for GitHub merge preparation.

## Verification

| Check | Result |
| --- | --- |
| `pwsh -NoProfile -File tools/Test-Affected.ps1` | 76/76 tests PASS; 8 cached classes |
| Repeat with unchanged inputs | 76 cached PASS results; no tests launched |
| Isolated copy: change `SandboxSessionProbe.cs` | 32/32 PASS; only `DemoAuditTests`, `DemoRepositoryTests`, and `SandboxSessionProbeTests` selected |
| Isolated copy: add a failing `AttachmentSessionTests` test | Exit 1; failed class omitted from cache, 7 other classes retained |
| Restore that test file | 5/5 PASS; only `AttachmentSessionTests` rerun |
| Change unmapped `UsbMonitor.cs` in isolated copy | `-Plan` selects full suite |

The temporary source mutations were confined to an isolated copy. Project lookup tree now links to the runner. Windows Lab and UI acceptance checks remain separate from these automated unit tests.

## Next step

Use `tools/Run.ps1 test` or `verify` for local development, `plan` to inspect selection, and `full` for GitHub merge preparation.
