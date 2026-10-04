---
id: 005
title: What are the semantics of Claude Code's statusLine rate_limits?
labels: [wayfinder:research]
parent: map
status: closed
assignee: Claude (research agent)
blocked_by: []
---

## Question

For the `rate_limits` object in Claude Code's statusLine stdin JSON (five_hour, seven_day, spend_limit): are the windows fixed (start at first message) or rolling? Exactly when is the object absent or partial (before first API response, API-key / Bedrock / Vertex users, Team / Enterprise, spend-limit gateways)? Does `used_percentage` include usage from claude.ai web / Desktop chat on the same account? With several concurrent Claude Code sessions each invoking the statusLine, how should a single Snapshot file be written so the freshest value wins (e.g. which field identifies observation time)? Any other model-specific windows (e.g. per-model weekly limits) present in the payload?

## Context

Findings: `docs/research/claude-rate-limits.md` on branch `research/claude-rate-limits`.

## Resolution

Full findings are in `docs/research/claude-rate-limits.md` on branch `research/claude-rate-limits`.

**Windows**
- `five_hour` is documented as "rolling". Nothing official says when it starts.
- `seven_day` resets at a fixed weekly time assigned to each account.
- `resets_at` is always present alongside its Window. QuotaBot uses it and never computes a Reset.

**When `rate_limits` is present**
- Only for Pro/Max (and spend-limit gateways), and only after the session's first API response.
- Each Window may be omitted on its own, and is omitted rather than sent as `null`.
- Reported missing, or appearing intermittently, for API-key, Bedrock, Vertex, Team and Enterprise users (GitHub reports, not docs).
- Desktop reportedly never runs the statusLine (#84904). This is evidence for "Does the Desktop Code tab run the user's statusLine?".

**Scope and model windows**
- Usage is account-level and covers claude.ai and Desktop chat too. It is only as fresh as the session's last API response.
- Per-model weekly limits (Opus, Sonnet, Fable) are not in the payload.

**Freshness**
- The payload carries no observation time, so the hook must stamp `observed_at`, but only when `cost.total_api_duration_ms` has increased for that `session_id`.
- Write atomic per-session files.
- QuotaBot merges them: the later `resets_at` wins, then the later `observed_at`.

**Open**
- Whether the 5-hour Window is anchored to the first message.
- Whether subagent calls advance the parent session's data.
- How a limit-reset grant appears in the payload.
- Team and Enterprise behaviour.
