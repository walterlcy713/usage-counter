# Plan contract: QuotaBot v1, round 4 (Claude data safety)

Driving decision: `docs/wayfinder/tickets/020-claude-polling-after-logout.md`, decided by Walter on 2026-10-07 ("A+B, 預設B, 要有機制提醒"). Product source: `docs/spec.md` §3.2 (rewritten), `docs/settings.md` (schema v2), `docs/bubble-copy.md` §4 (new copy), `CONTEXT.md` (Connected and Claude usage polling redefined), README "Claude Code" section.

## Feature spec

1. **Cache-only default (B).**
   - Claude Code is Connected whenever `.claude.json` has `oauthAccount`, whether or not polling is on or the CLI is installed.
   - The App reads `cachedUsageUtilization` at any age. It re-reads on a watcher change (debounced 2 s) and on a 5-minute fallback, always off the UI thread.
   - It never spawns while polling is off.
   - Claude is always shown when Connected: stale data with its age, or a notice when there is no data.
2. **Opt-in polling (A).**
   - Polling is off by default.
   - Turning it on from the tray or a reminder link opens a localised consent dialog. Only "Turn on" enables polling and sets `pollingConsentAt`.
   - Safeguards in Core `ClaudeUsagePoller`:
     - (b) a `claude auth status` pre-check before any spawn;
     - (c) a post-check after each spawn. If the CLI went from signed in to signed out, polling is auto-disabled (settings `polling=false`, consent cleared), with an ERROR log, a toast and a notice.
   - A missing CLI while polling is on gives a notice and pauses polling.
   - The r2 logout-pause, min-gap and SentToModel rules still apply.
3. **Reminders.** These apply only while polling is off and the Claude Snapshot is older than 60 minutes or missing:
   - a Card hint line with a "Turn on polling…" link that opens the consent dialog;
   - a Strip ⏳ marker with a tooltip;
   - a Robot reminder Bubble at most once per 24 h, persisted as `hints.lastPollingHintAt`;
   - a one-time first-run tray balloon, persisted as `hints.pollingIntroShown`.
4. **Settings v2.**
   - New keys: `providers.claudeCode.polling` (default `false`), `providers.claudeCode.pollingConsentAt`, and `hints`.
   - The v1→v2 migration forces `polling=false` and clears the consent, then backs up `settings.v1.json`.

## Acceptance criteria

- [x] `dotnet build QuotaBot.slnx -c Release`: 0 warnings, 0 errors. `dotnet test QuotaBot.slnx -c Release`: all pass. New tests cover:
  - **Core:**
    - `ClaudeAuthStatus` parsing (loggedIn true / false / garbage / timeout → unknown);
    - the poller's pre-check (signed out → no spawn, a new decision value);
    - the post-check (signed in → signed out → a new outcome);
    - the cache-only read path;
    - settings v1→v2 migration (polling forced false, `.v1` backup, hints defaults) and v2 defaults.
  - **App:**
    - the Connected decision under the new rules (account present + polling off → Connected);
    - reminder rules: 60-minute threshold, polling off only, Robot hint at most once per 24 h with persistence, intro balloon once;
    - consent flow: Cancel leaves polling off; Turn on sets polling and consent;
    - auto-disable on the post-check;
    - resx parity for every bubble-copy §4 line, in both languages.
- [x] `--render-snapshots` adds these PNGs:
  - `claude-stale-hint-card-<theme>-<lang>.png` and `claude-stale-hint-strip-<theme>-<lang>.png` (polling off, Snapshot 5 h old);
  - `claude-no-data-card-<theme>-<lang>.png`;
  - `consent-dialog-<lang>.png`;
  - `robot-polling-hint-<lang>.png`.
  - The tech-lead inspects them.
- [x] `QuotaBot.exe --smoke 12 --settings <temp> --view card` with a fresh temp settings file and **no** `--no-claude-spawn` flag:
  - spawns no `claude` process, because polling is off by default (verify via the log and a process check);
  - the log shows Claude Connected from the cache, the stale hint condition, and the intro balloon shown once;
  - a second run with the same settings does not show the intro again.
- [x] Migration smoke: copy a v1 settings file with `polling: true` to temp, start `--smoke 5`, and confirm the file is now v2 with `polling: false` and that `settings.v1.json` exists.
- [x] No test or smoke run spawns a real `claude -p "/usage"`. Fakes are used for the command and the auth status. The real `claude auth status` may run, because it is local.
- [x] Docs are consistent: spec §3.2, settings.md, bubble-copy §4, CONTEXT and README (already updated by the tech-lead) match the implementation. Any divergence is fixed in code, or raised.

## Surroundings survey

- **Core:**
  - `src/QuotaBot.Core/Claude/ClaudeUsagePoller.cs` (`PollAsync`, `PollDecision`), `ClaudeUsageCommand.cs` (spawn, `BuildEnvironment`), `ClaudeUsageCache.cs`, `ClaudePaths.cs`;
  - `Settings/AppSettings.cs` and `SettingsStore.cs` (the migration list is empty; v2 is the first real step).
- **App:**
  - `Services/ClaudePollLoop.cs` and `UsageHub.cs`, which hold the Connected logic (`ClaudeConnection.Decide`) and the cache-read path;
  - `Presentation/ViewModels.cs` (ProviderVm, the notice-only block, the stale marker for Codex), `BubbleEngine.cs`, `RobotController.cs`;
  - `Services/TrayService.cs` (polling toggle), `ToastService.cs`;
  - `Views/PanelView.xaml`, `Dev/SnapshotRenderer.cs`;
  - Localization resx.
- **Reuse:**
  - the Codex ⏳ stale marker for the Claude Strip marker;
  - the r2 notice-only block for the no-data and CLI notices;
  - ToastService for the auto-disable toast;
  - the H.NotifyIcon balloon for the intro.

## User-stated rules

- Walter: A+B, default B, with reminders for Desktop-only and VS Code-only users.
- No request may leave via the local ISP to Anthropic. QuotaBot itself makes no Anthropic requests; the CLI uses its own `settings.json` proxy (measured).
- Never read token values. Only `claude auth status` output and `.claude.json` fields already used are allowed.
- Same environment rules as r3: temp settings for smoke runs, no real Startup changes, no installers, no `--toast-test`.

## Decisions made on the user's behalf

- **One task.** Core and App are coupled through the new poller decision and outcome values and the settings schema.
- **The auth-status timeout** is 10 s. A timeout or unparseable output counts as "unknown", which skips the spawn this interval and is logged; it does not auto-disable.
- **The stale threshold for reminders** is 60 minutes, the same as the Codex ⏳.
- **The consent dialog** is a small modal WPF window owned by the widget, centred on the widget's monitor, with the localised copy from bubble-copy §4.
- **Auto-disable writes settings** (`polling=false`, consent `null`) through `SettingsService`, so the tray checkmark reflects it.
- **Existing installs** are migrated to polling off, because v1 never asked for consent.

## Feature-splits and blockers

- **No remote**: delivery mode is branch `feat/v1-claude-safety`, merged into `master` after a clean review. Re-packing produces a new Setup with `-Version 0.1.1` for Walter to install over 0.1.0. Installing stays manual.
