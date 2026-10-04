---
id: 016
title: Does v1 need the statusLine hook at all?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: [015]
---

## Question

Claude usage polling is proven: it is account-wide, covers Desktop, and produced no logouts ("Does /usage polling log the user out?"). Is the statusLine hook still worth its cost in v1? The cost is editing users' `settings.json`, chaining their command, and handling drift. Its only advantage is fresher data while the CLI is in use: every response instead of every 15 minutes.

## Resolution

**No hook in v1.** Walter, 2026-10-05.

- Claude usage polling becomes Claude's primary source and is **on by default**.
- Claude Code counts as Connected when the CLI is installed and logged in.
- The tray can turn polling off and states that it indirectly uses Claude Code's usage API.

This supersedes these earlier decisions:
- the Connect/Disconnect hook in "What is QuotaBot's product shape?";
- "opt-in, off by default" in "How does a Desktop-only Claude user get Usage?".

The hook moves to v2 if users ask for real-time Claude numbers. "Where does the Claude hook live, and how do Connect and Disconnect handle drift?" is out of scope.
