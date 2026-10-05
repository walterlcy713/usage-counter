# Plan contract: QuotaBot v1, round 1 (foundations)

Source of truth for product behaviour: [`docs/spec.md`](../docs/spec.md), plus `docs/settings.md`, `docs/bubble-copy.md` and `docs/robot-art-brief.md`. This round builds the **UI-independent foundations** from spec milestones M0 and M1 and the M4 asset export. App rounds follow as separate contracts once this lands (see *Feature-splits*).

## Feature spec

1. **Core data layer** (`src/QuotaBot.Core`): Codex source, usage Tracking (Reset, Mood, Strip Window, events), and the settings model and store. Wired into the existing Claude polling code. Fully unit-tested in a new `tests/QuotaBot.Core.Tests`.
2. **Robot sprite export** (`tools/robot-export`): a dependency-free Node script that renders the code-drawn placeholder "Mecha 96" (character D on branch `prototype/robot`, `prototypes/robot.prototype.html`) into the asset contract from `docs/robot-art-brief.md` §1, writing `assets/robot/*.png` and `assets/robot/robot.json`.
3. **M0 platform spikes** (`spikes/`, throwaway, outside `QuotaBot.slnx`): WinRT toast from an unpackaged app with an AUMID shortcut; transparent always-on-top render cost at 8 fps; Ctrl-polling click-through. Results are written up in `docs/spikes/m0.md`.

## Acceptance criteria

- [x] `dotnet build QuotaBot.slnx -c Release` succeeds with 0 warnings and 0 errors.
- [x] `dotnet test QuotaBot.slnx -c Release` passes. The tests cover:
  - Codex slot swap (7-day in `primary`, `secondary` null);
  - `limit_id` filter (`null` and `"codex"` accepted, anything else skipped);
  - `rate_limits: null` events skipped;
  - newest Snapshot chosen by line `timestamp` across `sessions/**` and `archived_sessions/`, not by file order or mtime;
  - incremental append read, including a partial trailing line;
  - Window ids from `window_minutes` (±5%);
  - ±1 dip rule (max within the same Window when `resets_at` is within ±60 s);
  - Reset expiry (past `resetsAt` gives 0% and `IsReset`);
  - Mood (5-hour-only, thresholds 50/80, no 5-hour Window gives Chill, no data gives Sleep);
  - Strip Window fallback to the shortest general Window;
  - events (`UsageStep` per 10% per Window, `AlertCrossed`, `Reset`, `Connected`, `LoggedOut`), deduplicated and re-armed after Reset;
  - settings defaults, atomic save, `.bad` on corrupt file, unknown keys preserved, `schemaVersion` migration hook;
  - the former Probe `--selftest` cases (`/usage` text parser, child-environment sanitising).
- [x] `dotnet run --project tools/QuotaBot.Probe -c Release -- --codex-once` prints one JSON line with the latest Codex Snapshot from the real `%USERPROFILE%\.codex`. It must equal the result of `node tools/codex-latest.mjs`, a small independent reference script added by the Core task that scans all rollouts for the greatest-timestamp qualifying `token_count`, on `observedAt` and each Window's `usedPercent` and `resetsAt`.
- [x] `node tools/robot-export/export.mjs` writes these 14 files:
  - the 9 base strips `assets/robot/{idle_chill,idle_sweat,idle_panic,sleep,hover,click,talk,celebrate,alert}.png`, rendered in the chill Mood except the three idles and `sleep`;
  - the 4 Mood variants `assets/robot/{hover,talk}@{idle_sweat,idle_panic}.png`;
  - `assets/robot/robot.json`, whose values match `docs/robot-art-brief.md` §1.
- [x] `node --test "tools/robot-export/*.test.mjs"` passes. (The original wording, `node --test tools/robot-export/`, fails on Node 24, which reads a bare directory as a module name; see the ledger.) It asserts:
  - PNG dimensions are 96 × (96·frames);
  - RGBA colour type;
  - transparent corner pixels;
  - frame 1 of `idle_chill` has opaque pixels at the visor centre (48, 36);
  - frame 4 of `hover` differs from frame 1;
  - the manifest's frame counts match the strip widths.
- [x] `docs/spikes/m0.md` exists and records:
  - (a) whether a plain WinRT toast was delivered, evidenced by `ToastNotificationManager.History` count > 0 for the AUMID, plus the shortcut and AUMID setup used and its cleanup;
  - (b) average CPU % over 60 s for the transparent 96→192 px 8 fps window, plus its working set;
  - (c) the click-through toggle implementation (`WS_EX_TRANSPARENT` and `GetAsyncKeyState` polling), with a unit-level check of the style-bit toggling;
  - a recommendation for each.
- [x] No spike project is referenced from `QuotaBot.slnx`, and every temporary Start-menu shortcut the spikes create is removed.

## Surroundings survey

- **Target**: this repo, `C:\Walter\Project\usage-counter`, branch `main`. There is no remote yet; Walter will create the GitHub repo later.
- **Existing code**:
  - `src/QuotaBot.Core/Usage/Snapshot.cs` (records);
  - `src/QuotaBot.Core/Claude/*` (Claude usage polling: `ClaudePaths`, `ClaudeUsageCache`, `UsageTextParser`, `ClaudeUsageCommand`, `ClaudeChildEnvironment`, `ClaudeUsagePoller`);
  - `tools/QuotaBot.Probe/Program.cs` (soak runner with an inline `SelfTest`);
  - `QuotaBot.slnx`.
- There are no tests, no App and no assets yet.
- **Composition map**:
  - JSON: `System.Text.Json` with defensive `TryGetProperty` reads, as in `ClaudeUsageCache.cs`.
  - Files: read with `FileShare.ReadWrite | FileShare.Delete`, as in `ClaudeUsageCache.Read`.
  - Paths: env override, then home folder, as in `ClaudePaths`.
  - Time: `DateTimeOffset now` passed in, as in `ClaudeUsagePoller.PollAsync`. New code takes `TimeProvider` or an explicit `now`, never `DateTimeOffset.Now` inside logic.
  - No logging framework yet. Core returns results and the Probe or App logs them.
- **New mechanisms (decisions below)**: xunit test project; Node-based asset export; `spikes/` folder.

## User-stated rules

- Official, local data sources only. QuotaBot never calls usage APIs itself.
- Never change `~/.claude/settings.json` or any proxy setting.
- Bandwidth: NuGet and npm now bypass the metered proxy. Do not download anything large beyond the NuGet packages named here. No `npm install`: the Node tool uses only built-ins.
- Repo docs are in English. Use the vocabulary of `CONTEXT.md`.

## Decisions made on the user's behalf

- **Round split**: the full v1 contract (M0–M6) is too large for one partition. The App (M2–M5) consumes the Core API shaped here, so it would fold into one giant task. So v1 runs as sequential contracts: this round (foundations), then App shell + Views, then Robot runtime + Alerts + Ship. *Why*: forge partitions once, and coupled work must fold.
- **Tests**: xunit (`xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, latest stable via `dotnet add package`), project `tests/QuotaBot.Core.Tests`, `net10.0`. *Why*: the de-facto .NET default, and no test framework exists yet.
- **`Window` gains `int? LengthMinutes = null`** (an optional trailing positional parameter, so existing call sites compile). Claude Windows set 300 or 10080; Codex sets `window_minutes`. *Why*: Card labels (`3d`) need the length, and the id alone is lossy.
- **Labels are structured, not localised, in Core**: `WindowKind { FiveHour, Week, Other }` + `LengthMinutes` + `Model` (e.g. `"Sonnet"` from `seven_day_sonnet`). The App formats them per language. *Why*: Core stays UI- and language-free.
- **Sprite export in Node with no dependencies**: the D draw code uses only `fillStyle`, `fillRect` and `clearRect`. A tiny raster context plus a `zlib` PNG encoder reproduces it exactly. *Why*: avoids porting about 250 lines of drawing to C#, and avoids a headless-browser download.
- **Mood variants for `hover` and `talk`**: the brief says these follow the current Mood's colours, but strips are pre-rendered. They are therefore exported per Mood (chill is the base file; sweat and panic are `<anim>@<mood>.png`), and the manifest lists them under `moodVariants`. *Why*: Mood visibility is the Robot's whole point, and runtime tinting can't reproduce screen and chest-light changes.
- **Spikes** live in `spikes/<name>/` as standalone projects, outside the solution. *Why*: throwaway per the spec.

## Feature-splits and blockers

- **Inputs the r2 contract must name**:
  - `CodexSource`, `UsageTracker`, `SettingsStore`/`AppSettings` and `AppPaths` (r1 APIs that have only test callers so far);
  - wiring `settings.advanced.claudeConfigDir` into `ClaudePaths` and the `/usage` child environment (r1 has no override hook);
  - spec §6 M0's unmeasured GPU, integrated-graphics and mixed-DPI checks, which move to M4 acceptance.
- **Next contracts** (not this round): `quotabot-v1-r2-app` (M2 shell, tray, settings wiring, i18n, M3 Strip/Card) and `quotabot-v1-r3-robot-ship` (M4 runtime, M5 Alerts, M6 Velopack/CI/README). Each is written after this round merges.
- **Delivery**: there is no Git remote, so a PR cannot be opened. This is a capability limit, not a decision. Delivery mode is `branch`: the integrated result lands on `feat/v1-foundations` for Walter to merge, and opening a PR waits until the GitHub repo exists.
