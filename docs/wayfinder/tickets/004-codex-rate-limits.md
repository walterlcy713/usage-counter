---
id: 004
title: What are the semantics of Codex's rate_limits?
labels: [wayfinder:research]
parent: map
status: closed
assignee: Claude (research agent)
blocked_by: []
---

## Question

In Codex rollout files (`$CODEX_HOME/sessions/YYYY/MM/DD/rollout-*.jsonl`, `token_count` events), what exactly do `rate_limits.primary` / `secondary` mean? Fixed windows (start at first use) or rolling? Which `window_minutes` values occur across plans (free / plus / pro / team / enterprise / API-key login), and can either be null or absent? How reliable is `resets_at`? Which other fields (`credits`, `plan_type`, `rate_limit_reached_type`, `limit_id`) matter for display? Where else might the latest event live (`archived_sessions`, sqlite state DBs), and what is the cheapest correct way to find the newest Snapshot without scanning every file?

## Context

Findings: `docs/research/codex-rate-limits.md` on branch `research/codex-rate-limits`.

## Resolution

Full findings are in `docs/research/codex-rate-limits.md` on branch `research/codex-rate-limits`. They are based on 477 local `token_count` events from a Plus account plus the openai/codex source.

**Windows**
- `primary` and `secondary` are header slots, not fixed Windows. Identify each Window by `window_minutes`, with ±5% tolerance.
- A 7-day-only Snapshot does happen (for example, Plus on 2026-08-01). Pro currently has no 5-hour Window.
- Windows are **fixed**: each starts at the first request after the previous one expires. They are not rolling.

**`resets_at`**
- It is an upper bound that jitters by about 16 s.
- Paid, banked or global resets can silently replace it. On 10-03 the weekly Window dropped from 8% to 0% and its reset moved from 10-08 to 10-10.

**Which events to use**
- Use `rate_limits` only when `limit_id` is `null` or `"codex"`.
- Skip events where `rate_limits` is null.
- `rate_limit_reached_type` is set only on a 429.
- `credits` is the only signal for flex-pricing accounts.
- Codex's own `/status` treats data as stale after 15 minutes.

**Finding the newest Snapshot**
- Scan `sessions/**` and `archived_sessions/` together.
- Don't trust the date folder or the mtime: NTFS freezes mtime because of how Codex writes.
- Tail every rollout and take the greatest line `timestamp`.
- Cache each file's size and re-read only files that grew.
- `state_5.sqlite` can be used to speed this up, but it is not authoritative. Ignore `.jsonl.zst`.

**Concurrent sessions**
- Usage can dip by 1 point between sessions. Tolerate ±1, or show the recent max within the same Window.

**Open**
- Shapes for non-Plus plans are known from code and docs only. API-key logins probably have all Windows null.
