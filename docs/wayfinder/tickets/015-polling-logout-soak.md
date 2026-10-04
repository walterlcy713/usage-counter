---
id: 015
title: Does /usage polling log the user out?
labels: [wayfinder:task]
parent: map
status: open
assignee: Claude
blocked_by: [007]
---

## Question

Does the opt-in Claude usage polling decided in "How does a Desktop-only Claude user get Usage?" log the user out of Claude Code over hours of use on Windows (#95822)? This uses the cache-first strategy with a `claude -p "/usage"` spawn when the cache is older than 15 minutes.

AFK. Build the Claude usage source in `QuotaBot.Core` plus a headless soak runner. Run it for several hours from a clean environment, with no Claude-host or proxy variables, as if QuotaBot were launched from Explorer. Then read its logs.

Record:
- spawn count;
- outcome classes;
- any logged-out results;
- whether the Claude CLI and Desktop stayed logged in;
- cache-vs-spawn ratio;
- spawn duration.

Also record whether the CLI reaches Anthropic without an inherited `HTTPS_PROXY`.
