# Plan contract: QuotaBot v1, round 5 (detect /login while polling waits)

Driving report (Walter, 2026-10-07, on installed 0.1.1):

1. He turned polling on while the CLI was signed out. The pre-check showed the "run /login" notice.
2. He signed in with `/login` in a terminal.
3. QuotaBot kept showing the notice until he toggled polling off and on.
4. Toggling polling back on also showed the consent dialog again, although consent had already been given.

Evidence: the installed log at 10:37:11 shows `decision=CliSignedOut … checking again next interval` (15 min). `~/.claude/.credentials.json` was rewritten at 10:38:40 by `/login`. The re-enable at 10:39 polled OK (`auth=SignedIn->SignedIn`).

Product sources:
- `docs/spec.md` §3.2 (updated below by the tech-lead);
- `docs/wayfinder/tickets/020-claude-polling-after-logout.md`;
- the r4 code: `ClaudePollLoop`, `UsageHub`, `ClaudeAuthStatus`, `PollingConsent`, `TrayService`.

## Feature spec

1. **Fast sign-in detection while polling waits.** This applies when polling is on and the last pre-check said the CLI is signed out (`CliSignedOut`) or the auth state is Unknown (`AuthUnknown`).
   - **Watch for changes.** Watch `~/.claude/.credentials.json` (or `$CLAUDE_CONFIG_DIR/.credentials.json`, or `claudeConfigDir`) and the state file `.claude.json`, for change, create and rename events.
     - Watch only. **Never open or read the credentials file.**
     - Debounce events for 2 s.
   - **Fallback.** Run a check every 60 s while in that state.
   - **On a trigger,** run `claude auth status` through the same `SpawnGate`, so it never overlaps a spawn.
   - **If the result is SignedIn:**
     - clear the sign-in notice;
     - run one poll immediately, through the normal poller with its gate, pre-check and post-check;
     - return to the normal interval.
   - **If not SignedIn,** keep waiting.
   - Stop the watchers and the fallback timer as soon as the state is left, polling is turned off, or the App exits.
2. **No repeat consent.**
   - Turning polling on shows the consent dialog only when `pollingConsentAt` is null. That covers first use, and use after an auto-disable, which clears consent.
   - If consent is already recorded (the user turned polling off from the tray, which keeps consent), turning it on again enables it immediately.

## Acceptance criteria

- [x] `dotnet build QuotaBot.slnx -c Release` gives 0 warnings. `dotnet test QuotaBot.slnx -c Release` passes. The new tests cover:
  - while waiting signed-out, a credentials-file change event triggers an auth check after the debounce. SignedIn leads to an immediate poll; SignedOut leads to waiting.
  - the 60 s fallback triggers an auth check when there are no file events;
  - the watchers and timer are disposed when the state is left, when polling is turned off and on Dispose;
  - the auth check during waiting goes through `SpawnGate` and never overlaps a spawn;
  - the credentials file is never opened. Fake the file watcher and assert no read API is called; or design the watcher abstraction so it only exposes change events.
  - consent: with `pollingConsentAt` set, turning polling on doesn't show the dialog; with it null, it does.
- [x] Default-off smoke (fresh temp settings, without `--no-claude-spawn`) still starts 0 `claude.exe`.
- [x] Waiting-state smoke, using fakes only: a dev-only switch or test harness simulates "signed out, then credentials file touched, then signed in" with a fake auth check and a fake command. The log shows the trigger, the auth check and the immediate poll. No real `/usage`.
- [x] The README "Claude Code" section and spec §3.2 match. The tech-lead updates the docs.

## Surroundings survey

- `ClaudePollLoop` already pauses on logout and wakes on state-file change (r2 `WaitForLoginAsync`).
  - Extend that waiting machinery rather than adding a parallel one.
  - The signed-out pre-check path currently just waits a full interval.
- `ClaudeAuthStatus.CheckAsync` is local: 0 TCP connections were measured on 2026-10-07, both signed in and signed out.
- `ClaudeUsagePoller.SpawnGate` is the process-wide gate.

## User-stated rules

- Never read token values or the credentials file. Watching change notifications is allowed.
- No real `/usage` in tests or smoke runs, and never enable polling in any settings file that is run.
- Keep the safety guarantees from r4: the gate, the post-check, the marker, and auto-disable.

## Decisions made on the user's behalf

- **Fallback interval: 60 s.**
  - Why: an auth check takes about 0.5 s, is local and makes no network calls, so this is cheap. It covers credential stores that aren't files.
- **Debounce: 2 s.**
  - Why: `/login` rewrites `.credentials.json` and then `.claude.json` within seconds.
- **The waiting-state auth check takes `SpawnGate`.**
  - Why: it is a CLI process too, and the r4 rule is that no QuotaBot `claude` processes overlap.
- **Consent is shown only when `pollingConsentAt` is null.**
  - Why: r4 already decided that turning polling off from the tray keeps consent. Re-asking contradicted that.

## Delivery

- Branch `feat/v1-login-detect`, merged into `master` after a clean review.
- Re-pack as 0.1.2.
