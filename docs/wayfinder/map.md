---
title: QuotaBot — usage widget for Claude Code & Codex
labels: [wayfinder:map]
---

## Destination

A build-ready spec for **QuotaBot**: a distributable, always-on-top Windows widget (WPF, tray-controlled) showing Claude Code and Codex plan Usage, with nothing left to decide before `/forge` or a build session takes it.

## Notes

- Domain: Windows desktop app (C# WPF, .NET 10) reading local Provider data. Vocabulary lives in [`CONTEXT.md`](../../CONTEXT.md); use its terms.
- Skills each session should consult: `grilling` + `domain-modeling` for grilling tickets, `prototype` for prototype tickets, `research` for research tickets.
- Standing preferences: talk to Walter in Cantonese; repo docs in English. Official, local data sources only — no unofficial APIs. Never change `~/.claude/settings.json` or any proxy setting without Walter's explicit approval in chat.
- Execution override (Walter, 2026-10-05): the map may carry build work where Walter asks for it. Started with the Claude usage source plus a soak runner for "Does /usage polling log the user out?".
- Machine bandwidth rule (see `~/.claude/CLAUDE.md`): no large downloads, clones or installs without checking the proxy and asking Walter.

## Decisions so far

- [What is QuotaBot's product shape?](tickets/001-product-shape.md): Distributable Windows WPF widget. Shows local, official-source Usage % in three Views (Strip / Card / Robot), with Velopack updates, an EN/繁中 UI and no telemetry.
- [What are the semantics of Claude Code's statusLine rate_limits?](tickets/005-claude-rate-limits.md): Pro/Max only, after the first response. Account-wide Usage, Windows may be omitted, use `resets_at`. The hook stamps `observed_at` on new responses and QuotaBot merges per-session files.
- [Can a Velopack-installed WPF app do toasts, start-with-Windows and auto-update?](tickets/006-velopack-wpf-platform.md): Yes. The in-place install path is stable; toasts use the Velopack AUMID; Startup uses a shortcut via `--shortcuts`. Disconnect runs in the uninstall hook, the tray uses H.NotifyIcon.Wpf, and Ctrl is detected by polling.
- [How does Claude Code on Windows run statusLine, and can a hook chain an existing one?](tickets/003-windows-statusline-chaining.md): Yes. A NativeAOT hook runs the original through bash or PowerShell with byte-exact pass-through and a Job Object. Connect edits only `command`, atomically; Disconnect restores only if the command is unchanged.
- [What are the semantics of Codex's rate_limits?](tickets/004-codex-rate-limits.md): Windows are identified by `window_minutes`, not slot, and are fixed, not rolling. `resets_at` can shift. Filter on `limit_id`. Find the newest Snapshot by line timestamp across all rollouts, not by mtime or folder.
- [Does the Desktop Code tab run the user's statusLine?](tickets/002-desktop-statusline.md): No. Only the terminal CLI runs it, and `rate_limits` arrives after the first response. Desktop-only Claude use is invisible to the hook.
- [Can QuotaBot read Claude Usage from the CLI's /usage output?](tickets/014-usage-command-source.md): Yes. `claude -p "/usage"` takes about 3 s and costs $0, but it is backed by the OAuth usage endpoint through Claude Code's own login, and it can serve a silently cached result. There is also a logout race risk. CodexBar uses the same fallbacks.
- [How does a Desktop-only Claude user get Usage?](tickets/007-desktop-only-claude.md): Claude usage polling (opt-in at the time; made the default by "Does v1 need the statusLine hook at all?"). It reads Claude Code's `cachedUsageUtilization` first and spawns `claude -p "/usage"` only when the cache is more than 15 minutes old. statusLine wins when fresher.
- [Does /usage polling log the user out?](tickets/015-polling-logout-soak.md): No logouts across 13 spawns in 2.5 h. The cache is the real data path and the `/usage` text is unreliable. Desktop-only use means one spawn every 15 minutes.
- [What drives Strip and Mood when a Provider has no 5-hour Window?](tickets/008-no-five-hour-window.md): Strip falls back to the shortest Window; Mood counts only real 5-hour Windows, else chill. Card labels come from length (`5h`, `Week`, `3d`, `Week · Sonnet`).
- [Should old Snapshots be marked Stale after all?](tickets/011-stale-revisited.md): No greying. Card shows Snapshot age, and Codex rows older than 60 minutes get a ⏳ marker for unseen use on other devices.
- [Does v1 need the statusLine hook at all?](tickets/016-hook-in-v1.md): No. Claude usage polling is the primary Claude source, on by default. The hook moves to v2.
- [Is shipping v1 unsigned still acceptable?](tickets/012-signing-revisited.md): Yes. v1 ships unsigned, and the README covers SmartScreen and Smart App Control. Post-v1 signing is deferred.
- [What should Strip and Card look like?](tickets/010-strip-card-look.md): Rings. Strip is one small ring pill per Provider; Card is one ring per Window with label and Reset countdown. Colours are green, amber and red at 50% and 80%.
- [What should the Robot look like, and what's the art brief?](tickets/009-robot-art-brief.md): "Mecha 96", a chibi mecha with 96×96 strips at 8 fps. Mood shows on the visor face and chest light, and hover ends in a thumbs-up. v1 uses the code-drawn placeholder; the brief is in `docs/robot-art-brief.md`.
- [What does the Robot say?](tickets/017-bubble-copy.md): Copy is in `docs/bubble-copy.md`. 繁中 is written Chinese, and the +10% event fires for every Window.
- [What is in the settings file?](tickets/018-settings.md): Schema is in `docs/settings.md`. Theme follows Windows, placement is anchor corner plus offset, and the Claude poll interval is file-only.
- [Assemble the hand-off spec](tickets/019-spec-assembly.md): `docs/spec.md`, with milestones M0–M6 and acceptance checks. §7 lists the defaults awaiting confirmation.
- [How should QuotaBot get Claude Usage after polling signed out the CLI?](tickets/020-claude-polling-after-logout.md): A + B. The default is cache-only, with no spawns. Polling is opt-in behind a consent dialog, with an auth-status pre-check and post-check that auto-disables it on sign-out. Stale-data reminders steer Desktop-only and VS Code-only users.

## Not yet specified

_Nothing left. The destination is reached: see `docs/spec.md`._


## Out of scope

- Robot walking around the desktop (Shimeji-style). Ruled out for now and could come back as a future effort.
- Multiple accounts per Provider.
- Mac/Linux UI. The data layer stays portable, but no UI is built for those platforms.
- Token counts and cost display.
- QuotaBot calling usage APIs itself: OAuth endpoints, claude.ai, `wham/usage`, browser cookies. The only exception is indirect use through Claude Code's `/usage`; see "Does v1 need the statusLine hook at all?".
- Code signing in v1. Post-v1 signing (SignPath Foundation, which is free but shows "SignPath Foundation" as publisher and needs a CI build, versus alternatives) is a separate effort after release; the terms are in "Is shipping v1 unsigned still acceptable?".
- [Where does the Claude hook live, and how do Connect and Disconnect handle drift?](tickets/013-hook-lifecycle.md): the statusLine hook was removed from v1 by "Does v1 need the statusLine hook at all?". It is a v2 candidate.
