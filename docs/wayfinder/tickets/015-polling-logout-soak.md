---
id: 015
title: Does /usage polling log the user out?
labels: [wayfinder:task]
parent: map
status: closed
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

## Progress

**Interim, 2026-10-05 04:15.** The soak started at 01:40 with an 8 h run and is still running.

- 11 scheduled polls, all at 15 min intervals and all spawned, plus 3 manual runs at start-up.
- **0 logouts.** The account was unchanged throughout.
- **Every scheduled spawn refreshed the cache.** `fetchedAtMs` landed about 2 s after each spawn, so the authenticated fetch succeeded each time.
- **Without an inherited proxy**, the CLI still reaches Anthropic, through the `env` block in Claude Code's own `settings.json`.
- **The `/usage` text was header-only on every run** (outcome `Unavailable`), yet the cache still refreshed. The research run at 00:50 had shown rows, but it inherited the Desktop host env. Conclusion: the cache is the real data path, and a spawn is just a "refresh the cache" kick.
- **Desktop use never refreshed the cache.** Cache age was always exactly the poll interval, so cache-first saves spawns only when the interactive CLI is also in use.
- **Spawn time**: 2.8–3.7 s.
- **Usage tracked Desktop activity**: five_hour rose from 21% to 38% over the run. This confirms the source is account-level.

## Resolution

**No logouts observed.** Walter stopped the soak early, at 04:16, after about 2.5 h. That is enough for this pass.

- 13 spawns in total: 11 at 15-minute intervals plus 2 manual.
- 0 `LoggedOut` results. The account was unchanged and every scheduled spawn refreshed the cache. Claude Code Desktop and CLI stayed usable throughout.

**What this changes in the design**
- The cache (`cachedUsageUtilization`) is the real data path. A spawn only refreshes it.
- The `/usage` text was header-only on every run, so text parsing remains a fallback and must never be relied on.
- When the user works only in Desktop, every poll spawns, because Desktop never refreshes the cache.
- QuotaBot needs no proxy handling for this source.

**Residual risk**
- #95822 stays open upstream, and 2.5 h is a short sample.
- The polling log keeps recording `loggedIn` so a later logout would be visible. Review it after the first real week of use.
