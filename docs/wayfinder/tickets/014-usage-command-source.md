---
id: 014
title: Can QuotaBot read Claude Usage from the CLI's /usage output?
labels: [wayfinder:research]
parent: map
status: closed
assignee: Claude (research agent)
blocked_by: []
---

## Question

Desktop never runs statusLine (see "Does the Desktop Code tab run the user's statusLine?"). Can QuotaBot get accurate account-level Claude Usage by driving the Claude Code CLI's own `/usage` output on Windows?

- **Invocation**: interactive in a ConPTY, `claude -p "/usage"`, or another mode. Does it make a model request or consume quota?
- **Output**: what does the text look like in the current version, and how stable has the format been? Which Windows does it show (5-hour, weekly, per-model weekly) and with what Reset precision?
- **Cost**: startup time and cost per poll. Is there a safe polling cadence?
- **Failure modes**: not logged in, API-key auth, Team/Enterprise, an update prompt, a trust-folder prompt, a first-run screen.
- **Prior art**: how does CodexBar (macOS menu-bar app showing Codex and Claude limits) obtain Claude and Codex usage, which source does it prefer, and is there a Windows port or equivalent?

The OAuth usage endpoint is explicitly out of this question: Walter ruled it out.

## Context

Findings: `docs/research/usage-command-source.md` on branch `research/usage-command-source`.

## Resolution

Full findings are in `docs/research/usage-command-source.md` on branch `research/usage-command-source`. Tested on 2.1.216, Pro account.

**What works**
- `claude -p "/usage"` prints the current session (5-hour) and current week Usage as text in about 3 s.
  - It makes no model request and costs $0.
  - Percentages are floored integers; Reset times are local and truncated to the minute.
  - The parser anchors on the "Current session" / "Current week (…)" labels.
- `get_usage` over `--input-format stream-json` returns exact timestamps. The SDK names it `usage_EXPERIMENTAL_MAY_CHANGE_DO_NOT_RELY_ON_THIS_API_YET`.
- A "Sonnet only" weekly row appears only on Max and Team plans. Other per-model rows depend on server flags.

**Important caveat**
- `/usage` itself reads the OAuth usage endpoint, using Claude Code's own stored login. QuotaBot never handles a token, but the source is that endpoint indirectly.

**Caching**
- Claude Code caches the result in `~/.claude.json` → `cachedUsageUtilization`, which includes `fetchedAtMs`. It refreshes at most every 5 minutes.
- When the endpoint fails, it may serve that cache up to 60 minutes old without saying so.

**Failure modes**
- A non-subscription login prints a cost block instead.
- A rate-limited endpoint with no cache prints only a header.
- Intermittent failures show as exit 5 or an empty `result` (#87983).
- No trust prompt appears in `-p` mode.
- The output format silently changed once (#62092).

**Logout risk**
- Each spawn may start a token refresh. A short-lived process can log the user out (#95822, open).

**CodexBar (macOS)**
- Claude sources in order: the OAuth endpoint, then a PTY scrape of the CLI, then browser cookies. It polls the CLI at most every 15 minutes.
- Codex sources in order: the `wham/usage` endpoint, then `codex app-server` `account/rateLimits/read`.
- There is no official Windows port. CodexBar-Win's cookie-decrypting builds were flagged as infostealers and withdrawn.

**Recommendation if adopted**
- Make it opt-in.
- Run `claude -p "/usage" --output-format json --no-session-persistence` in an empty folder with a 20 s timeout.
- Poll every 10–15 minutes and back off at least 5 minutes after a rate-limit.
- Rank it below a fresher statusLine Snapshot.

**Open**
- Whether Desktop's bundled `claude.exe` is usable for this when run on its own.
- The endpoint's rate limit.
- How Max, Team and Enterprise rows look.
- The logout race on Windows.
- Per-spawn startup network traffic.

**Incident**
- One test run sent `/usage` to the model as a prompt by mistake, because Git Bash rewrote the path. That cost about 25k tokens.
