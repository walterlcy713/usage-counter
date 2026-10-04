---
id: 007
title: How does a Desktop-only Claude user get Usage?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: [002, 014]
---

## Question

If the Desktop Code tab does not run `statusLine` (per "Does the Desktop Code tab run the user's statusLine?"), what should QuotaBot do for users who only use Claude via the Desktop app — accept that Claude stays un-Connected for them, show a hint, or find another official local source? If the Desktop tab does run it, close this ticket as moot.

## Resolution

Walter chose option (c), 2026-10-05: an opt-in **Claude usage polling** source, off by default.

**How it works**
1. Read Claude Code's own cache, `cachedUsageUtilization` in `.claude.json`.
   - The file is `~/.claude.json`, or `$CLAUDE_CONFIG_DIR/.claude.json` when that variable is set.
   - Use the cache as-is when its `fetchedAtMs` is within 15 minutes and its `accountUuid` matches the logged-in account.
2. Otherwise run `claude -p "/usage" --output-format json --no-session-persistence` in an empty folder, with a 20 s timeout.
   - Then re-read the cache.
   - Fall back to parsing the `/usage` text if the cache wasn't refreshed.
3. A fresher statusLine Snapshot always wins.
4. The tray item must state that this indirectly uses Claude Code's usage API.

**Accepted trade-off**: `/usage` is backed by the OAuth usage endpoint, but Claude Code calls it with its own login and QuotaBot never handles a token.

**Logout risk** (#95822): Walter asked to build it and check the logs for logouts rather than gate on a separate test. That check is tracked in "Does /usage polling log the user out?".
