# USB Safe Import

## Start a task

- Use the assigned issue or task brief for scope and acceptance criteria. Use Git and verification evidence to establish what actually shipped.
- Check the active checkout with `git status --short --branch` and `git rev-parse HEAD`. Preserve existing edits. Read [project status](docs/STATUS.md) and the task's latest handoff if one exists.
- Keep each chat focused on one task. State assumptions that affect implementation and turn acceptance criteria into checks. Search for relevant symbols and read only the files and logs needed for those checks.
- Đối với những tính năng chưa quen thuộc, đừng viết code từ đầu. Hãy tìm kiếm các dự án mã nguồn mở trên GitHub, so sánh những cách triển khai khác nhau, sau đó mới bắt tay vào thực hiện.
- Make the smallest change that meets the criteria. Keep unrelated refactors and speculative features outside the task.

## Security boundaries

- Keep demo intake restricted to fixtures pinned by hash. Keep parsing of arbitrary untrusted files off the host and fail closed when validation fails.
- Keep Windows Sandbox data shares read-only. Treat device trust and Job Objects according to their actual guarantees. Keep host policy changes out of automated runs.

## Verify and hand off

- Use the focused checks first. For Windows build and automated tests, follow [USB Guard](UsbGuard/README.md) and report Windows lab evidence separately.
- Record the exact snapshot, checks and outcomes, pending items, and next action when a task crosses chats or goes to QA. Use the [handoff format](WORKFLOW.md#handoff-format).
- Update [project status](docs/STATUS.md) only when the verified baseline or a project-wide blocker changes.
