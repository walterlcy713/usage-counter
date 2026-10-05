---
id: 018
title: What is in the settings file?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: []
---

## Question

What does QuotaBot persist, where, and in what shape?

- Which settings appear in the tray and which are file-only.
- Defaults, and how they survive Velopack updates and uninstall.
- How the window position behaves across Views of different sizes and across monitor changes.
- How the schema version migrates.

## Context

Draft for Walter to confirm: [`docs/settings.md`](../../settings.md).

## Resolution

Walter, 2026-10-05: the draft is accepted. It is now [`docs/settings.md`](../../settings.md).

- `settings.json` lives in `%LOCALAPPDATA%\QuotaBot` and is written atomically. It survives updates and is removed on uninstall.
- Start with Windows is the Startup shortcut itself and is not stored in the file.
- Theme defaults to **following Windows app mode** (Q44).
- The window is placed by **anchor corner plus offset** and falls back to the primary monitor (Q45).
- The Claude poll interval is **file-only**: minimum 5 minutes, default 15 (Q46).
- `schemaVersion` migrates step by step with a backup, and unknown keys are kept.
