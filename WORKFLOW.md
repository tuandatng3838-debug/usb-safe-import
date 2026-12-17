---
tracker:
  kind: github
  provider:
    repo: tuandatng3838-debug/usb-safe-import
    token: "$GITHUB_TOKEN"
  active_states: [open]
  terminal_states: [closed]
  required_labels: [symphony-ready]
polling:
  interval_ms: 10000
workspace:
  root: ~/.local/share/symphony/usb-safe-import/workspaces
hooks:
  after_create: |
    git -c safe.directory=/mnt/d/ai_located/projectUSB clone --no-local -- /mnt/d/ai_located/projectUSB .
agent:
  max_concurrent_agents: 1
  max_turns: 1
codex:
  command: codex -c 'model="gpt-6.2-sol"' -c 'model_reasoning_effort="medium"' app-server
  approval_policy: never
  thread_sandbox: workspace-write
---

Work on {{ issue.identifier }} in the isolated checkout.

{{ issue.title }}

{{ issue.description }}

Read [AGENTS.md](AGENTS.md), [project status](docs/STATUS.md), and the latest
handoff if this issue has one. If `/mnt/d/ai_located/AGENTS.md` exists, apply
its workspace rules as well. Confirm the checkout and acceptance criteria
before editing. Keep work in the issue checkout for review.

The issue and its checkout carry the handoff between roles:

1. Astra sets the acceptance criteria and marks the issue `symphony-ready`.
2. The implementation agent works for one turn and reports the fields in
   [Handoff format](#handoff-format). Keep working changes accessible in the
   issue checkout. The maintainer can copy the report to the issue.
3. Astra changes the issue to `symphony-review` and assigns an independent QA
   agent to inspect the same snapshot. QA reports pass, a specific failure,
   or a test that still needs the Windows lab. Astra requeues only the failed
   acceptance items. The maintainer integrates after review.

This run performs the implementation role. Keep command output focused and
leave labels, pushes, and merges to the maintainer. Keep demo intake restricted
to pinned fixtures and keep host policy changes out of automated runs.

## Codex chats

For manual work, open Codex in the USB Safe Import checkout and provide one
issue or task brief per chat. For the same task, save a checkpoint before
compacting when context is crowded. Open a fresh chat when switching tasks or
when requesting independent QA. A QA brief needs the original acceptance
criteria, the exact snapshot to inspect, its diff, and the available evidence.

**Start prompt**

> Work on <issue or task brief>. Read AGENTS.md and docs/STATUS.md. Check the
> Git state and read this task's latest handoff if available. State the
> acceptance checks, then proceed within scope.

**Handoff prompt**

> Check the current Git state and record a concise handoff using the format
> below. Include checks that still need to run and the next concrete action.

## Handoff format

Use the issue as the durable handoff when available. If the issue cannot be
updated from the chat, return the handoff to the maintainer. For a task without
an issue, save it in `docs/handoffs/<task-id>.md`.

- Task ID, goal, and acceptance items met or pending.
- Checkout path and tested commit SHA. For uncommitted work, include the base
  SHA and the exact changed paths, including relevant untracked files.
- Key changes and decisions needed to continue.
- Commands run, environment and results, with pending Windows lab checks
  called out explicitly.
- Blockers and the next concrete action.
