---
id: 003
title: How does Claude Code on Windows run statusLine, and can a hook chain an existing one?
labels: [wayfinder:research]
parent: map
status: open
assignee:
blocked_by: []
---

## Question

On Windows, how does Claude Code (2.1.x) execute a `statusLine` command — which shell (Git Bash / cmd / PowerShell), working directory, quoting rules, timeout, `refreshInterval`/`padding` interplay, and what it does with stderr, exit codes and multi-line output? Given that, can a small hook exe set as `statusLine.command` transparently chain a user's original command (pass stdin through, print its stdout unchanged, survive the original failing or being slow) without visible change to the user's status line? Also: how should a Connect step safely edit `settings.json` (user vs project vs managed settings precedence, `CLAUDE_CONFIG_DIR`, concurrent edits by Claude Code itself)?

## Context

Findings: `docs/research/windows-statusline-chaining.md` on branch `research/windows-statusline-chaining`.
