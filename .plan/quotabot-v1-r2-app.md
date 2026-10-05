# Plan contract: QuotaBot v1, round 2 (App, Strip and Card)

Product source of truth: [`docs/spec.md`](../docs/spec.md) §4.1, §4.2, §4.5, §3.2–§3.3, plus `docs/settings.md` and `CONTEXT.md`. This round builds the WPF App that shows real Usage in the Strip and Card Views, controlled from the tray. The Robot runtime, Bubble, Alerts/toasts and Velopack/updates are round 3 (`quotabot-v1-r3-robot-ship`).

Inputs carried from r1 (`.plan/quotabot-v1-r1-foundations.md` → *Feature-splits*), all consumed here:
- `CodexSource`, `UsageTracker`, `SettingsStore`/`AppSettings` and `AppPaths`, which so far have only test callers;
- wiring `settings.advanced.claudeConfigDir` into `ClaudePaths` and the `/usage` child environment.

## Feature spec

1. **`src/QuotaBot.App`**: a WPF exe that runs as a single instance with a tray icon and a borderless always-on-top widget.
   - It wires the r1 Core to live data:
     - Codex through `CodexSource` (30 s rescan);
     - Claude through `ClaudeUsagePoller`, on a `settings.advanced.claudePollMinutes` timer when polling is on;
     - both feeding `UsageTracker`, which ticks every 30 s.
   - It renders the **Strip** and **Card** Views in the Rings design, and handles:
     - placement by anchor corner plus offset;
     - drag;
     - click-through with Ctrl;
     - System/Dark/Light theme;
     - opacity;
     - English and 繁中 with live switching.
   - All tray items in spec §4.5 persist through `SettingsStore`, and the App reloads when `settings.json` is edited.
   - The **Robot** View in r2 shows a static, DPI-correct frame of `assets/robot/idle_chill.png`. The animation is r3.
   - Start with Windows toggles a Startup-folder shortcut to the running exe. "Check for updates" is present but disabled (r3).
2. **Core addition**: `ClaudePaths.GlobalStateFile(string? configDirOverride)`. `ClaudeUsageCommand` takes an optional `configDirOverride`; when set, the child process gets `CLAUDE_CONFIG_DIR`. Both get tests.
3. **Repo hygiene**: a CI workflow (build and test), a `README.md` (what it is, privacy, install notes including SmartScreen and Smart App Control, data sources, build) and an MIT `LICENSE`.

## Acceptance criteria

- [x] `dotnet build QuotaBot.slnx -c Release` has 0 warnings and 0 errors, and `QuotaBot.slnx` includes `src/QuotaBot.App` and `tests/QuotaBot.App.Tests`.
- [x] `dotnet test QuotaBot.slnx -c Release` passes. The new tests cover:
  - placement math: anchor/offset to window rect and back, nearest-corner on drop, clamping to the work area, missing monitor falling back to the primary, sizes in DIPs at 100%, 125% and 150%;
  - duration and label formatting in en and zh-Hant (§4.2 strings, as specified in the task brief);
  - localisation key parity: every key exists in both en and zh-Hant;
  - view-model mapping from `ProviderView`: ring colour thresholds at 50 and 80, `reset` state, ⏳ marker, `7d ·` prefix in Strip, provider order and visibility;
  - the Startup-shortcut toggle against a temp folder;
  - `SettingsService` reloading on an external edit and ignoring its own saves;
  - the Claude `configDirOverride` (state-file path and child environment).
- [x] `src/QuotaBot.App/bin/Release/net10.0-windows10.0.19041.0/QuotaBot.exe --render-snapshots <dir>` exits 0 and writes these PNGs, rendered off-screen at 1.0 DPI:
  - the 7 prototype scenarios (as named in the task brief);
  - × {strip, card};
  - × {dark, light};
  - × {en, zh-Hant};
  - = 56 files named `<scenario>-<view>-<theme>-<lang>.png`.
  - Later a review added an 8th scenario, `claude-logged-out`, so the renderer now writes 64 files. The 56 named here are a subset.
  - The tech-lead inspects a sample against the Rings prototype (branch `prototype/strip-card`, variant B).
- [x] `QuotaBot.exe --smoke 20 --settings <temp>\settings.json --no-claude-spawn` runs 20 s against real data and then exits 0. Its log (`<temp>\logs\…`, a log dir redirected next to the settings file in smoke mode) shows:
  - startup;
  - a Codex Snapshot from the real `~/.codex`;
  - a Claude Snapshot read from Claude Code's cache, or "not connected" with the reason;
  - the tray created;
  - a clean shutdown;
  - no unhandled exceptions.
- [x] Single instance: while a `--smoke 20` instance runs, a second `QuotaBot.exe --smoke 5` with the same settings path exits 0 within 3 s and logs "already running, signalled", and the first instance logs "show requested".
- [x] `.github/workflows/ci.yml` builds and tests `QuotaBot.slnx` on `windows-latest` with .NET 10. It is validated by YAML parse; there is no remote to run it on.
- [x] `README.md` and `LICENSE` (MIT) exist. The README states the privacy promise from spec §1 and the SmartScreen and Smart App Control note from §5.

## Surroundings survey

- **Target**: this repo, branch `master` (renamed from `main`). No remote yet.
- **Existing**:
  - Core namespaces `Usage`, `Claude`, `Codex`, `Tracking` and `Settings`, with public APIs as in r1;
  - `tests/QuotaBot.Core.Tests` (xunit);
  - `assets/robot/*` (sprites and `robot.json`);
  - spikes with `ClickThrough.cs` (WS_EX_TRANSPARENT and Ctrl polling) and shortcut creation through `IShellLinkW`/`IPropertyStore` (`spikes/toast/Program.cs`).
- **Composition map**:
  - Data: `CodexSource` (with `RefreshFailed` pushing to the log), `ClaudeUsagePoller`, `UsageTracker`.
  - Settings: `SettingsStore` plus `AppPaths`.
  - Click-through: port `spikes/widget/ClickThrough.cs`.
  - Shortcut COM interop: port from `spikes/toast/Program.cs`.
  - Tray: `H.NotifyIcon.Wpf` (decided in r1 research).
  - JSON: System.Text.Json.
  - Tests: xunit, matching `tests/QuotaBot.Core.Tests/QuotaBot.Core.Tests.csproj`.
  - No logging framework exists; one is introduced here as a decision.

## User-stated rules

- Official, local data sources only. QuotaBot never calls usage APIs itself; it only runs the user's `claude` CLI.
- Never modify `~/.claude/settings.json`, proxy settings or system settings. Tests and smoke runs use temp settings paths and temp Startup folders, never the real Startup folder.
- NuGet bypasses the proxy, so the only new package allowed is `H.NotifyIcon.Wpf`. No npm.
- Repo docs are in English, using `CONTEXT.md` vocabulary. Walter wants the build driven to the end without questions.

## Decisions made on the user's behalf

- **One App task, plus one independent hygiene task.** The App consumes every Core API, and its parts (services, views, tray) are mutually coupled, so per the forge partition rule they fold into one task. CI, README and LICENSE consume nothing from it.
- **Target framework** `net10.0-windows10.0.19041.0`, needed for WinRT toasts in r3 (M0 finding). Exe name `QuotaBot`. The App is per-monitor-v2 DPI aware through `app.manifest`.
- **No MVVM framework**: a small `ObservableObject` base class. *Why*: one package fewer, and the UI is small.
- **Localisation**: `.resx` (`Strings.resx` for en, `Strings.zh-Hant.resx`) behind a `Loc` singleton with a string indexer, raising `PropertyChanged("Item[]")` on language change for live switching. *Why*: standard .NET satellite resources, and live switching without a restart.
- **Logging**: a minimal file logger, `Log`, writing `AppPaths.LogsDir\quotabot-yyyyMMdd.log` and keeping 7 days. *Why*: spec §3.2 and §8 need logs, and no logger exists yet.
- **No acrylic blur** in v1. The panel is a solid translucent colour (spec §4.2 says "blurred if supported"). *Why*: DWM blur on layered transparent WPF windows is unreliable.
- **Ring** is a custom `UsageRing` `FrameworkElement` drawn with `StreamGeometry` arcs. *Why*: no chart dependency.
- **Snapshot mode** (`--render-snapshots`) and **smoke mode** (`--smoke`, `--settings`, `--no-claude-spawn`) are dev switches. *Why*: they make the UI and lifecycle agent-verifiable without driving the real desktop.
- **Check for updates** is a disabled tray item until r3 wires Velopack.

## Feature-splits and blockers

- **Round 3** (`quotabot-v1-r3-robot-ship`):
  - Robot animation runtime and Bubble;
  - Alerts and toasts;
  - Velopack packaging and updates, enabling "Check for updates", plus the release workflow;
  - M4 checks for GPU, integrated graphics and mixed DPI.
- **Delivery**: no remote, so delivery mode is `branch` (`feat/v1-app`), merged into `master` after a clean self-review. Walter authorised driving to the end.
