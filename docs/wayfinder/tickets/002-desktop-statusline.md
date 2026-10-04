---
id: 002
title: Does the Desktop Code tab run the user's statusLine?
labels: [wayfinder:task]
parent: map
status: open
assignee:
blocked_by: []
---

## Question

Does the Claude desktop app's Code tab execute the `statusLine` command from `~/.claude/settings.json` (and so deliver `rate_limits`), or only the terminal CLI? Official docs are silent; this needs an empirical check.

HITL: requires Walter's approval to temporarily point `statusLine` at a probe that appends its stdin to a scratch file (keeping the existing `dir [branch]` output), then one turn in a Desktop Code-tab session and one in a terminal CLI session, then restoring the original setting. Record: ran or not in each surface, and whether `rate_limits` was present.
