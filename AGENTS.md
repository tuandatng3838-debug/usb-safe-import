# USB Safe Import

## Start a task

- Use the assigned issue or task brief for scope and acceptance criteria. Use Git and verification evidence to establish what shipped.
- Check the active checkout with `git status --short --branch` and `git rev-parse HEAD`. Preserve existing edits. Consult the relevant sections of [project status](docs/STATUS.md) and the latest task handoff if available.
- Use [ARCHITECTURE.md](ARCHITECTURE.md) for module responsibilities and dependencies, then consult the relevant [lookup tree](docs/WORK-TREE.md) entry before searching source, tests, or logs. Expand only when listed files cannot answer a specific question.
- Keep each chat focused on one task. Use acceptance checks to bound retrieval.
- For the main checkout, use jCodeMunch `local/projectUSB`, jDocMunch `local/projectUSB-docs`, and QMD collection `projectusb-docs`.

## Security boundaries

- Restrict demo intake to fixtures pinned by hash. Keep parsing of arbitrary untrusted files off the host and fail closed on validation failure.
- Keep Windows Sandbox data shares read-only. Treat device trust and Job Objects according to their actual guarantees. Keep host policy changes out of automated runs.

## Verify and hand off

- Use `pwsh -NoProfile -File tools/Run.ps1 <action>` for local build/test: `build`, `test` (affected), `plan`, `verify` (build + affected), or `full` (GitHub merge verification: build + full suite). Follow [USB Guard](UsbGuard/README.md) and report Windows lab evidence separately.
- Follow the [Windows lab workflow](docs/WINDOWS-LAB-WORKFLOW.md). Prefer the command line. Preserve the working Windows session and verify the lab account, session, and target process before collecting evidence. Use the local bridge's predefined operations. Verify UI acceptance criteria through the app's actual UI flow.
- Before closing each task, follow the [completion checklist](WORKFLOW.md#task-completion) to refresh the lookup tree, record task progress, and create or update the handoff file.
- Update [project status](docs/STATUS.md) only when the verified baseline or a project-wide blocker changes.
