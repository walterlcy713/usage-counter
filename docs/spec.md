# UsageCounter v1 — build spec

UsageCounter is an always-on-top Windows desktop widget that shows how much of the user's **Claude Code**, **Codex**, and **Antigravity** (**Gemini** & **Claude**) plan quota is used. It is controlled from a tray icon and renders as a compact concentric dual-ring strip with a hover detail bar.

This spec is the destination of the wayfinding map (`docs/wayfinder/map.md`). Every decision traces to a ticket in `docs/wayfinder/tickets/`, quoted by name. Vocabulary is defined in [`CONTEXT.md`](../CONTEXT.md); this spec uses those terms: Provider, Connected, Usage, Window, Reset, Snapshot, Stale, Alert, View, Strip, Card, Robot, Mood, Bubble, Claude usage polling.

Companion documents, which are part of this spec:
- [`docs/settings.md`](settings.md): settings schema, defaults, placement and migration.
- [`docs/bubble-copy.md`](bubble-copy.md): every Robot line in English and 繁中, plus the selection rules.
- [`docs/robot-art-brief.md`](robot-art-brief.md): sprite asset contract, palette, Mood colours, frame-by-frame animation.

---

## 1. Scope

**In v1**
- Windows 10 1903+ and Windows 11, x64. The app is .NET 10 WPF, distributable to anyone, and installed per-user with Velopack.
- Providers: **Codex**, read from local rollout files; **Claude Code**, read from Claude Code's own cache with opt-in Claude usage polling (§3.2); and **Antigravity Gemini** + **Antigravity Claude**, read automatically via `agy usage --json`.
- Compact concentric dual-ring strip UI with hover detail bar. Tray-controlled. UI in English and 繁中 (書面語).
- Alerts (toast plus Robot animation), auto-update from GitHub Releases, Start with Windows.
- Unsigned installer, with a README section on SmartScreen and Smart App Control. Public repo, MIT.

**Not in v1** (see the map's *Out of scope*)
- statusLine hook / Connect flow (a v2 candidate).
- Multiple accounts per Provider.
- Mac or Linux UI (but the Core stays portable).
- Token counts or cost.
- UsageCounter calling any usage API itself: OAuth endpoints, claude.ai, `wham/usage`, cookies.
- Robot walking around the desktop.
- Code signing. Post-v1 signing is revisited after release; SignPath terms are in "Is shipping v1 unsigned still acceptable?".

**Privacy**
- No telemetry and no crash reporting.
- The only network traffic UsageCounter itself makes is the update check.
- Claude usage polling is off by default. When the user turns it on, it runs the user's own `claude` CLI, which talks to Anthropic as it normally does, with Claude Code's own sign-in and proxy settings.

---

## 2. Architecture

```
UsageCounter.slnx
├─ src/UsageCounter.Core        net10.0 class library, no UI and no Windows-only APIs
│   ├─ Usage/               Snapshot, Window, Provider, SnapshotSource   (exists)
│   ├─ Claude/              Claude usage polling                         (exists, see §3.2)
│   ├─ Codex/               Codex rollout reader                         (exists, r1, §3.1)
│   ├─ Tracking/            per-Provider state, Reset handling, events   (exists, r1, §3.3)
│   └─ Settings/            schema v1, load/save/migrate                 (exists, r1, docs/settings.md)
├─ src/UsageCounter.App         net10.0-windows WPF exe: windows, Views, tray, toasts, Robot runtime
├─ tests/UsageCounter.Core.Tests
└─ tools/UsageCounter.Probe     headless soak runner                         (exists)
```

- **Core** must stay free of WPF and Win32 so a future Mac or Linux UI can reuse it ("What is UsageCounter's product shape?").
- **App packages**:
  - `H.NotifyIcon.Wpf` 2.4.1 for the tray;
  - `Velopack` for install and update;
  - toasts through plain WinRT `ToastNotificationManager` (fallback: Windows App SDK `AppNotificationManager`; decided in M0).
  - No Community Toolkit notifications package, because it is archived ("Can a Velopack-installed WPF app do toasts, start-with-Windows and auto-update?").
- **Data flow**:
  1. Each Provider source produces Snapshots.
  2. `Tracking` keeps the latest Snapshot per Provider, applies the Reset and display rules, and raises events.
  3. The App renders the current View and turns events into Bubbles, Robot animations and toasts.
- **Files**: everything lives under `%LOCALAPPDATA%\UsageCounter\`:
  - `current\`: Velopack install;
  - `settings.json`;
  - `logs\`;
  - `claude-probe-cwd\`.

---

## 3. Data

### 3.1 Codex source (exists in `src/UsageCounter.Core/Codex`)

Source: "What are the semantics of Codex's rate_limits?"

- **Root**: `settings.advanced.codexHome`, else `%CODEX_HOME%`, else `~/.codex`.
  - Codex is **Connected** when `sessions/` exists under the root.
- **Files**: every `rollout-*.jsonl` under `sessions/**` **and** the flat `archived_sessions/`. Ignore `.jsonl.zst`.
- **Finding the newest Snapshot**:
  - Read each file's tail backwards and take the `event_msg` with `payload.type == "token_count"` and the **greatest line `timestamp`** across all files.
  - Never choose files by folder date or mtime. NTFS mtime is frozen for files Codex keeps open.
  - Cache per-file size. On change, read only the appended bytes.
  - Watch with `FileSystemWatcher`, plus a 30 s size-rescan fallback.
- **Event filter**:
  - Skip events whose `rate_limits` is null.
  - Accept only `rate_limits.limit_id` that is null or `"codex"`.
- **Windows**:
  - `primary` and `secondary` are slots only. Each non-null slot becomes a Window identified by `window_minutes`: 300 ±5% is `five_hour`, 10080 ±5% is `seven_day`, anything else keeps its length.
  - Codex Windows are fixed, not rolling.
  - `resets_at` is epoch seconds and is an upper bound that can move (a paid or global reset). Always take the latest value.
- **Dips**: concurrent sessions can report Usage 1 point lower. Within the same Window (same `resets_at` ±60 s), display the maximum seen.
- **Observed time** is the event's line `timestamp`.

### 3.2 Claude source: cache by default, opt-in Claude usage polling

Sources: "How does a Desktop-only Claude user get Usage?", "Does v1 need the statusLine hook at all?", "Does /usage polling log the user out?" and **"How should UsageCounter get Claude Usage after polling signed out the CLI?"** (which supersedes the earlier "on by default").

- **Connected**: Claude Code is Connected when the global state file (`.claude.json`, honouring `claudeConfigDir` and `CLAUDE_CONFIG_DIR`) has `oauthAccount`. The CLI does not need to be present.
- **Default source (B)**: read `cachedUsageUtilization` from `.claude.json` and use it at any age, as long as its `accountUuid` matches. Re-read the file when it changes (watcher, debounced 2 s) and every 5 minutes as a fallback, always off the UI thread. No process is ever spawned.
- **Claude usage polling (A)**: opt-in and **off by default**.
  - **Turning it on**: from the tray or a reminder, it first shows a **consent dialog** (copy in `docs/bubble-copy.md` §4), but only if no consent is recorded yet. Only "Turn on" enables it and records `providers.claudeCode.pollingConsentAt`. Turning polling off from the tray keeps the consent, so turning it back on doesn't ask again. An auto-disable clears the consent.
  - **Each poll** runs every `settings.advanced.claudePollMinutes` (default 15, minimum 5) through `ClaudeUsagePoller`:
    1. Read the cache. If `fetchedAtMs` is within the interval, use it.
    2. **Pre-check (b)**: run `claude auth status`, which is local (no network traffic was observed). If `loggedIn` is false, or the check gives no answer (Unknown), don't spawn. For false, show the "CLI isn't signed in" notice.
       - While in either state, watch the CLI's credentials file and `.claude.json` for changes. UsageCounter only watches them and never reads the credentials file. A change is debounced 2 s, and there is also a 60 s fallback. Either one triggers another `auth status` check through `SpawnGate`. A check that answers differently from the state the wait started in (for example Unknown → SignedOut) ends the wait and runs a normal poll, so the pre-check rules — including the leftover-marker auto-disable — apply.
       - Once the check says signed in, clear the notice and poll immediately. The next poll comes a full interval after that one (r5).
    3. Run `claude -p "/usage" --output-format json --no-session-persistence` in `claude-probe-cwd`, with a 20 s timeout and the host-session variables stripped. The CLI applies its own proxy settings from `~/.claude/settings.json`.
    4. Re-read the cache. A refreshed cache is the Snapshot. The `/usage` text is only a fallback.
    5. **Post-check (c)**: run `claude auth status` again. If it went from signed in to signed out:
       - turn polling **off** and clear the consent;
       - log ERROR;
       - show a toast and a Card notice, with the copy in bubble-copy §4.
    6. The logout-pause, min-gap and SentToModel rules from r2 still apply while polling is on.
  - **CLI not found while polling is on**: show a notice and pause polling. The cache source (B) keeps working.
- **Reminders** (only while polling is off, and the Claude Snapshot is older than **60 min** or missing):
  - **Card**: a hint line under the Claude header that offers both routes, "turn on Claude usage polling" (clickable; shows the consent dialog only if no consent is recorded) or "run /usage in Claude Code".
  - **Strip**: a ⏳ marker on the Claude pill, with the hint as a tooltip.
  - **Robot**: a hint Bubble, at most once every 24 h (persisted in `hints.lastPollingHintAt`).
  - **First run**: a one-time tray balloon explaining where Claude numbers come from (persisted in `hints.pollingIntroShown`).
- **Windows shown**: `five_hour`, `seven_day`, `seven_day_sonnet` and `seven_day_opus` when present. The last two are per-model and appear in Card only.
- **Logging**: every cache read and every poll logs its decision, outcome, duration and `loggedIn`, plus each auth pre-check and post-check result.

### 3.3 Tracking rules (exists in `src/UsageCounter.Core/Tracking`)

- **Reset**: a Window whose `resetsAt` is in the past displays **0%** with the label "reset". The next Snapshot replaces it ("Should old Snapshots be marked Stale after all?").
- **No greying by age**:
  - Card shows each Provider's "updated x ago".
  - A Codex Snapshot older than **60 min** shows ⏳. Its hover text says use on other devices may not be counted.
- **Strip Window**: the Provider's `five_hour` Window, else its shortest general Window ("What drives Strip and Mood when a Provider has no 5-hour Window?").
- **Mood**:
  - Input: the highest Usage among the **real 5-hour Windows** of the Providers shown in the widget (Connected and not hidden in the tray). The Bubble uses the same set. Toasts are about quota, not the widget, so they still fire for any Connected Provider.
  - Below 50%: chill. 50% up to 80%: sweat. 80% and above: panic. These thresholds are fixed.
  - No 5-hour Window anywhere: chill.
  - No shown Provider, or no Snapshot yet: sleep.
- **Window labels**: `5h`, `Week` (繁中: 5小時, 本週), otherwise a computed length (`3d`). Per-model Windows add a suffix, e.g. `Week · Sonnet`.
- **Events** (deduplicated per Window):
  - `UsageStep`: crossing each 10% step, any Window.
  - `AlertCrossed`: crossing `alerts.thresholdPercent`.
  - `Reset`: `resetsAt` passed, or a new Window started.
  - `Connected`.
  - `LoggedOut`.
- Steps and thresholds are re-armed after a Reset.

---

## 4. Presentation

### 4.1 Widget window

- Borderless and transparent (`AllowsTransparency`), with no taskbar button. Always on top by default.
- Per-monitor DPI aware (v2 manifest).
- Single instance: a second launch brings the existing widget forward and exits.
- **Placement**: anchor corner plus offset, as in `docs/settings.md`. The window grows away from its anchor when the View changes, is clamped to the work area, and falls back to the primary monitor.
- **Drag** anywhere on the widget to move it. On release, the anchor becomes the nearest corner.
- **Click-through**: optional; sets `WS_EX_TRANSPARENT`. Holding **Ctrl** makes the widget interactive.
  - Ctrl is detected by polling `GetAsyncKeyState` every 30–50 ms. Never use a global keyboard hook.
  - Ctrl does not work while an elevated window has focus.
- **Theme** follows Windows app mode by default (`system`), or is forced dark or light.
- **Opacity** is 100, 85, 70 or 50% and applies to the panel background. Text and the Robot stay opaque.
- Provider order is Claude Code, Codex, Antigravity Gemini, Antigravity Claude. Hidden or un-Connected Providers are omitted.

### 4.2 Strip and Card: the Rings design

Source: "What should Strip and Card look like?". The reference prototype is on branch `prototype/strip-card`, variant B.

**Strip**
- One pill per Provider, side by side.
- Each pill has a ring (about 22 px, 4 px stroke), bold `NN%`, the muted Provider name and, below, the time to Reset (`3h40m`).
- A non-5-hour Window is prefixed with its length (`7d · 5d2h`).

**Card**
- One block per Provider.
- Header: name (plus ⏳) on the left and "updated x ago" on the right.
- One ring per Window (about 52 px, 6 px stroke) with `NN%` inside. Below each ring: the label, then the time to Reset (`3h 40m`, `2d 14h`, or `reset`).

**Colours**: green below 50%, amber 50–80%, red 80% and above, for both rings and numbers.

**Panel**: a translucent rounded panel (8 px radius), blurred if supported, in dark or light theme. Font: Segoe UI Variable, falling back to Segoe UI.

### 4.3 Robot View

Sources: "What should the Robot look like, and what's the art brief?" and `docs/robot-art-brief.md`.

- **Character**: Mecha 96. Sprites are 96 × 96, loaded from `assets/robot/<animation>.png` strips plus `robot.json`.
  - Displayed at **1×** (default) or **2×**, scaled by whole device pixels with nearest-neighbour sampling.
  - The image is sized in device pixels: 96 or 192 device px, converted to DIPs using the monitor DPI. Then 1.5× display scaling never produces a fractional sprite scale (M0 finding, `docs/spikes/m0.md`).
- **v1 art**: the code-drawn placeholder (character D in `prototype/robot`), exported once to PNG strips (M4).
- **Animation runtime** (8 fps):
  - Priority: running one-shot > `talk` (while a Bubble is visible) > Mood loop (`idle_chill`, `idle_sweat`, `idle_panic` or `sleep`).
  - `hover` plays when the pointer enters and holds its last frame (thumbs-up) until the pointer leaves.
  - `click` plays on click. `celebrate` plays on Reset. `alert` plays on `AlertCrossed`.
- **Bubble**: a speech balloon above the Robot, with copy and selection rules in `docs/bubble-copy.md`.
  - **Hover**: shows the status summary.
  - **Events**: event lines.
  - **Idle**: one chatter line every `robot.bubbleIntervalMinutes` (default 15, or off). Every third idle Bubble is a weekly reminder.
  - A Bubble shows for about 4 s, longer for 2 lines.
- Mood is shown only on the visor face and the chest light.

### 4.4 Alerts and toasts

- On `AlertCrossed` (default threshold 90%; the tray offers 70, 80, 90 or 95): show a toast if `alerts.toast` is on, and play the Robot `alert` animation if the Robot View is showing.
- On `Reset`: show a toast only if `alerts.resetToast` is on (off by default). Play `celebrate` if the Robot is showing.
- Toasts use Velopack's AUMID, `velopack.UsageCounter`. Never set a custom AUMID.
- Use plain `Windows.UI.Notifications`. The App targets `net10.0-windows10.0.19041.0`, calls `SetCurrentProcessExplicitAppUserModelID("velopack.UsageCounter")` at startup, never reads `ToastNotifier.Setting` (it throws until the shell indexes a new shortcut), and treats toast failures as logged and non-fatal. A dev build run without an install may fail its first toast (M0 finding, `docs/spikes/m0.md`).

### 4.5 Tray menu

1. Show / Hide
2. View ▸ Strip / Card / Robot
3. Providers ▸ ☑ Claude Code / ☑ Codex (visibility)
4. ☑ Claude usage polling (off by default). Turning it on shows the consent dialog only if no consent is recorded (§3.2).
5. ☑ Always on top
6. ☑ Click-through (hold Ctrl to interact)
7. Opacity ▸ 100 / 85 / 70 / 50%
8. Theme ▸ System / Dark / Light
9. Robot ▸ Size 1× / 2× · Bubble every 15 / 30 / 60 min / Off
10. Alerts ▸ Threshold 70 / 80 / 90 / 95% · ☑ Toast · ☑ Reset toast
11. Language ▸ System / English / 繁體中文
12. ☑ Start with Windows
13. Check for updates
14. Exit

Settings persistence, file-only options and migration follow `docs/settings.md`.

---

## 5. Install, update and release

Source: "Can a Velopack-installed WPF app do toasts, start-with-Windows and auto-update?" and "Is shipping v1 unsigned still acceptable?"

- **Install**: Velopack, per-user (`%LOCALAPPDATA%\UsageCounter`), no admin. Pack with `--shortcuts StartMenuRoot,Startup`, so Start with Windows is on by default.
  - The tray toggle deletes or recreates the Startup shortcut.
  - The state is the shortcut existing and not being disabled in Task Manager (StartupApproved), as `docs/settings.md` describes.
- **Updates**: the GitHub Releases source on the public repo.
  - Checks run at app start and every 24 h; each check is one API call.
  - "Check for updates" runs a check on demand.
  - Updates download in the background and apply on the next restart, or immediately from a "Restart to update" tray item when one is ready.
  - Releases must be **published**; draft releases are invisible to the updater.
- **Uninstall**: Velopack removes `%LOCALAPPDATA%\UsageCounter`. With no statusLine hook in v1, UsageCounter needs no uninstall hook.
- **Unsigned**: the README explains the SmartScreen "More info → Run anyway" step and that Windows 11 Smart App Control blocks unsigned apps.
- **CI**: a GitHub Actions workflow builds, tests, packs and publishes releases. This is also a prerequisite for SignPath later.

---

## 6. Build order and acceptance

Each milestone ends green: it builds, its tests pass, and its acceptance checks have been run by hand.

**M0 — Platform spikes** (throwaway). These close the remaining fog on the map.
- (a) A plain WinRT toast from an unpackaged WPF app with the Velopack AUMID shortcut. If that fails, the Windows App SDK fallback, with its bundle size measured.
- (b) Render cost of a transparent always-on-top window at 8 fps on integrated graphics and with mixed DPI.
- (c) Ctrl-polling click-through.
- **Accept**: a short write-up of the toast API choice, CPU and GPU numbers, and any change to §4.

**M1 — Core**
- Codex source (§3.1), Tracking (§3.3), settings model.
- Move the Claude self-test into `tests/UsageCounter.Core.Tests`.
- Test with fixture rollouts:
  - slot swaps (7-day in `primary`);
  - `limit_id` filtering;
  - archived files;
  - mtime-frozen files;
  - ±1 dips;
  - Reset expiry;
  - event deduplication and re-arming.
- **Accept**: unit tests pass, and a probe run against the real `~/.codex` matches `/status` in Codex.

**M2 — App shell**
- Single instance, the widget window (§4.1), tray (§4.5), settings load, save and file watch, logging, `en` and `zh-Hant` resources.
- **Accept**:
  - every tray item persists across a restart;
  - placement survives a View change and unplugging a monitor;
  - click-through and Ctrl work.

**M3 — Strip and Card** (§4.2)
- **Accept**: the scenarios in the Strip/Card prototype render correctly on dark and light desktops at every opacity and in both languages:
  - both Providers;
  - mid Usage and high Usage;
  - a Window past its Reset;
  - Codex without a 5-hour Window;
  - Codex ⏳;
  - Claude only with Sonnet.

**M4 — Robot** (§4.3)
- Export the placeholder strips and `robot.json` from `prototype/robot`, then build the animation runtime and the Bubble.
- **Accept**:
  - every animation plays with the frame counts and priorities from the brief;
  - hover holds the thumbs-up;
  - the idle Bubble cadence follows the setting;
  - the Robot is crisp at 1× and 2× at 100%, 125% and 150% display scaling.

**M5 — Alerts** (§4.4)
- **Accept**: crossing the threshold produces one toast and one `alert` animation; a Reset produces `celebrate`, plus a toast when that option is on.

**M6 — Ship** (§5)
- Velopack packaging, the GitHub Actions release workflow, and a README with install notes and the privacy statement.
- **Accept**: a fresh install on a clean user account starts with Windows and shows both Providers. It then updates to a newer published release and uninstalls cleanly.

---

## 7. Defaults chosen while assembling (for Walter to confirm)

These were not explicitly decided in a ticket. The assembly picked the conservative option.

1. Update checks run at start and every 24 h; updates apply on restart or from a "Restart to update" tray item.
2. Codex is watched with `FileSystemWatcher` plus a 30 s size-rescan fallback.
3. After `LoggedOut`, Claude polling pauses until `.claude.json` changes.
4. After `SentToModel`, Claude polling is disabled for the session and an error is logged.
5. A Bubble stays visible for about 4 s, longer for 2 lines.
6. A second launch focuses the running widget.
7. The Theme submenu is in the tray (System / Dark / Light).
8. Codex dip handling: a Window counts as the same if its `resets_at` is within ±60 s.
9. The repo gets a GitHub Actions release workflow from M6, even though v1 is unsigned.

## 8. Known risks

- **Logout race (#95822)**: 2.5 h of soak testing showed no logouts. The polling log records `loggedIn` on every poll; review it during the first week of real use.
- **Internal fields** such as `cachedUsageUtilization` in `.claude.json`, and Codex rollout shapes, are undocumented and can change. Read them defensively, and degrade to "not Connected" with a log entry, never a crash.
- **Smart App Control** blocks the unsigned v1 for some Windows 11 users.
- **Claude per-model weekly Windows** depend on plan and server flags; only Pro has been observed.
