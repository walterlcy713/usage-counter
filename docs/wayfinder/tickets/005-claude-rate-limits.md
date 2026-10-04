---
id: 005
title: What are the semantics of Claude Code's statusLine rate_limits?
labels: [wayfinder:research]
parent: map
status: open
assignee:
blocked_by: []
---

## Question

For the `rate_limits` object in Claude Code's statusLine stdin JSON (five_hour, seven_day, spend_limit): are the windows fixed (start at first message) or rolling? Exactly when is the object absent or partial (before first API response, API-key / Bedrock / Vertex users, Team / Enterprise, spend-limit gateways)? Does `used_percentage` include usage from claude.ai web / Desktop chat on the same account? With several concurrent Claude Code sessions each invoking the statusLine, how should a single Snapshot file be written so the freshest value wins (e.g. which field identifies observation time)? Any other model-specific windows (e.g. per-model weekly limits) present in the payload?

## Context

Findings: `docs/research/claude-rate-limits.md` on branch `research/claude-rate-limits`.
