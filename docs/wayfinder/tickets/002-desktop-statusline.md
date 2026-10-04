---
id: 002
title: Does the Desktop Code tab run the user's statusLine?
labels: [wayfinder:task]
parent: map
status: closed
assignee: Walter
blocked_by: []
---

## Question

Does the Claude desktop app's Code tab execute the `statusLine` command from `~/.claude/settings.json` (and so deliver `rate_limits`), or only the terminal CLI? Official docs are silent; this needs an empirical check.

HITL: requires Walter's approval to temporarily point `statusLine` at a probe that appends its stdin to a scratch file (keeping the existing `dir [branch]` output), then one turn in a Desktop Code-tab session and one in a terminal CLI session, then restoring the original setting. Record: ran or not in each surface, and whether `rate_limits` was present.

## Resolution

**No.** The Claude desktop app's Code tab does not run the user's `statusLine` command. Only the terminal CLI does. Tested 2026-10-05 on Claude Code 2.1.216.

**Method**
- Walter temporarily pointed `statusLine.command` at a probe. The probe appended stdin and `CLAUDE_CODE_ENTRYPOINT` to a log, then printed the original status line.
- Afterwards he restored the settings from a backup and deleted the probe files.

**Results**

| Surface | statusLine ran? | `rate_limits` |
|---|---|---|
| Desktop Code tab (2 sessions: usage-counter, cc-pos) | No, over ~10 min with many API responses | none |
| CLI (`claude` in a terminal) | Yes | present after the first response |

**What the CLI log showed**
- First run: `rate_limits: null`, `total_api_duration_ms: 0`.
- After the first response: `{"five_hour":{"used_percentage":0,"resets_at":1791148800},"seven_day":{"used_percentage":19,"resets_at":1791370800}}`.
- The 30 s refresh repeated an identical payload with an unchanged `total_api_duration_ms`. This confirms the hook should stamp `observed_at` only when that value increases.
- The five-hour `resets_at` was 05:20 local, about 1 min after the session's first request at 00:21. This is one sample suggesting the 5-hour Window is anchored to the first request. It is evidence for "Should old Snapshots be marked Stale after all?".

**Consequence**
- "How does a Desktop-only Claude user get Usage?" is live, not moot.
