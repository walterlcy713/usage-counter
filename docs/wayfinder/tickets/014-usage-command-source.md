---
id: 014
title: Can QuotaBot read Claude Usage from the CLI's /usage output?
labels: [wayfinder:research]
parent: map
status: open
assignee: Claude (research agent)
blocked_by: []
---

## Question

Desktop never runs statusLine (see "Does the Desktop Code tab run the user's statusLine?"). Can QuotaBot get accurate account-level Claude Usage by driving the Claude Code CLI's own `/usage` output on Windows?

- **Invocation**: interactive in a ConPTY, `claude -p "/usage"`, or another mode. Does it make a model request or consume quota?
- **Output**: what does the text look like in the current version, and how stable has the format been? Which Windows does it show (5-hour, weekly, per-model weekly) and with what Reset precision?
- **Cost**: startup time and cost per poll. Is there a safe polling cadence?
- **Failure modes**: not logged in, API-key auth, Team/Enterprise, an update prompt, a trust-folder prompt, a first-run screen.
- **Prior art**: how does CodexBar (macOS menu-bar app showing Codex and Claude limits) obtain Claude and Codex usage, which source does it prefer, and is there a Windows port or equivalent?

The OAuth usage endpoint is explicitly out of this question: Walter ruled it out.

## Context

Findings: `docs/research/usage-command-source.md` on branch `research/usage-command-source`.
