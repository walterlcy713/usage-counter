---
id: 020
title: How should QuotaBot get Claude Usage after polling signed out the CLI?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: []
---

## Question

On 2026-10-06 the installed v1 (polling on by default) ran `claude -p "/usage"` once at startup.

**What happened during that spawn (10:42):**
- The spawn took 9 s.
- `~/.claude/.credentials.json` was rewritten.
- The standalone Claude Code CLI ended up signed out: `claude auth status` reports `loggedIn: false`.
- The Desktop app's separate sign-in was unaffected.

**Diagnosis:**
- The cache never refreshed, and an App with no Snapshot hid Claude entirely.
- Network sampling showed `claude.exe` reaching Anthropic only via the droplet proxy, because Claude Code applies the `env` in `~/.claude/settings.json`. So the routing was not the cause.
- The likeliest cause is the upstream refresh race (#95822), which the soak in "Does /usage polling log the user out?" didn't hit.

How should QuotaBot get Claude Usage now?

## Resolution

Walter, 2026-10-07: **A + B, default B, with reminders.**

**B. Default source: read Claude Code's cache only, with no spawns**
- Use `cachedUsageUtilization` from `.claude.json`, at any age, and show it with "updated x ago".
- Claude Code is Connected when `.claude.json` has `oauthAccount`. The CLI does not need to be present for B.

**A. Claude usage polling: opt-in, off by default**
- Turning it on shows a consent dialog that explains the #95822 risk. It also says Desktop and VS Code sign-ins are unaffected.
- Safeguards:
  - (b) Before each spawn, run `claude auth status`, which is local: no network traffic was observed. If the CLI is signed out, don't spawn; show a sign-in notice instead.
  - (c) After each spawn, check again. If the CLI went from signed in to signed out, turn polling off, log an ERROR, and notify with a toast and a notice.

**Reminders, because Desktop-only and VS Code-only users never refresh the cache themselves**

Each reminder fires while polling is off and the Claude Snapshot is older than 60 minutes or missing:
- Card hint line.
- Strip ⏳ marker plus tooltip.
- Robot Bubble at most once every 24 hours.
- One-time first-run tray balloon.

Each reminder offers both routes: turn on polling, or run `/usage` in Claude Code.

**Dropped**: passing a proxy env to the spawn. It was disproved as the cause.

The existing installs' setting `polling: true` is migrated to `false`, because v1 never asked for consent.

## Follow-up measurement (2026-10-07)

After Walter signed in again with `/login`, `claude auth status --json` was run 3 times with no proxy env and the host variables stripped. Each run took about 0.5 s, exited 0 and reported `loggedIn: true`. netstat sampling every 30 ms saw **no TCP connections** on any run.

Not covered: a signed-in CLI whose access token has *expired*. That state can't be produced on demand without reading the credentials file, which QuotaBot never does. The first-week log review (spec §8) should watch for slow `auth status` checks or sign-out events.
