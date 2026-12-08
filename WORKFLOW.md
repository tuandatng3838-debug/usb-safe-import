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

Read the checkout's repository guidance and the workspace rules in
`/mnt/d/ai_located/AGENTS.md`. Use focused CLI output and tests first. The
Windows target uses .NET SDK 8.0.428. Record Windows-only checks that require
the Windows runner or lab. Keep work in the issue checkout for review.

The issue and its checkout carry the handoff between roles:

1. Astra sets the acceptance criteria and marks the issue `symphony-ready`.
2. The implementation agent works for one turn. It hands off the local commit
   or exact changed paths, test commands and outcomes, and any blocker.
3. Astra changes the issue to `symphony-review` and assigns an independent QA
   agent to inspect the same snapshot. QA reports pass, a specific failure,
   or a test that still needs the Windows lab. Astra requeues only the failed
   acceptance items. The maintainer integrates after review.

This run performs the implementation role. Keep command output focused and
leave labels, pushes, and merges to the maintainer. Keep demo intake restricted
to pinned fixtures and keep host policy changes out of automated runs.
