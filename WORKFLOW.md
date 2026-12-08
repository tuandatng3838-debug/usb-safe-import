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

Astra coordinates implementation and an independent review. Use one turn,
keep command output focused, and stop after a verified local commit or a
specific blocker. Return the commit and verification results. Leave GitHub issue state,
remote pushes, and merging to the maintainer. Keep demo intake restricted to
the pinned fixtures and keep host policy changes out of automated runs.
