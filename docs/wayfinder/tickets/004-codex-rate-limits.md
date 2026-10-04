---
id: 004
title: What are the semantics of Codex's rate_limits?
labels: [wayfinder:research]
parent: map
status: open
assignee:
blocked_by: []
---

## Question

In Codex rollout files (`$CODEX_HOME/sessions/YYYY/MM/DD/rollout-*.jsonl`, `token_count` events), what exactly do `rate_limits.primary` / `secondary` mean? Fixed windows (start at first use) or rolling? Which `window_minutes` values occur across plans (free / plus / pro / team / enterprise / API-key login), and can either be null or absent? How reliable is `resets_at`? Which other fields (`credits`, `plan_type`, `rate_limit_reached_type`, `limit_id`) matter for display? Where else might the latest event live (`archived_sessions`, sqlite state DBs), and what is the cheapest correct way to find the newest Snapshot without scanning every file?

## Context

Findings: `docs/research/codex-rate-limits.md` on branch `research/codex-rate-limits`.
