---
id: 008
title: What drives Strip and Mood when a Provider has no 5-hour Window?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: [004, 005]
---

## Question

Strip shows each Provider's 5-hour Window and Mood is driven by the highest 5-hour-Window Usage. What happens when a Provider's Snapshot has no 5-hour Window (a plan with different `window_minutes`, only a spend limit, or a missing primary)? Shortest Window instead, hide the Provider from Strip/Mood, or something else? Also: how Card labels Windows whose length isn't 5h / 7d.

## Resolution

Walter, 2026-10-05.

**Strip**
- Shows each Provider's 5-hour Window, or its shortest Window when there is none. Example: `Codex 7d 23%`.

**Mood**
- Counts only real 5-hour Windows. A Provider without one doesn't affect Mood.
- If no Connected Provider has a 5-hour Window, Mood is chill.

**Card labels**
- Labels are derived from Window length: `5h` and `Week`, otherwise a computed length such as `3d`.
- Codex lengths match `window_minutes` within ±5%.
- Per-model Windows add a suffix, e.g. `Week · Sonnet`.
- Claude per-model weekly Windows appear in Card only, never in Strip.
