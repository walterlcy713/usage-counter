# Plan contract: QuotaBot v1, round 3 (Robot, Alerts, Ship)

Product source of truth: [`docs/spec.md`](../docs/spec.md) §4.3–§4.5 and §5, [`docs/bubble-copy.md`](../docs/bubble-copy.md), [`docs/robot-art-brief.md`](../docs/robot-art-brief.md), `docs/settings.md`, `CONTEXT.md`. Builds on r1 (Core) and r2 (App), which are merged into `master`. This is the last v1 round. After it, every milestone M0–M6 in spec §6 is covered by automated checks, except the interactive M4/M5 checks and the M6 install/release checks. Those are manual items in `docs/releasing.md`.

## Feature spec

1. **Robot runtime** (App)
   - Inputs: the `assets/robot` strips and `robot.json`, including the `hover`/`talk` `moodVariants`.
   - Animation: 8 fps. Priority is a running one-shot, then `talk` while a Bubble is visible, then the Mood loop.
   - `hover` holds its last frame while the pointer stays on the Robot.
   - Triggers: click plays `click`; Reset plays `celebrate`; `AlertCrossed` plays `alert`.
   - Mood comes from `UsageTracker.Mood(now, connected)`.
   - The Robot is sized in device pixels, and the timer is paused while the Robot View is hidden.
2. **Bubble** (App): every line in `docs/bubble-copy.md`, as en and zh-Hant resx keys, with its placeholders and selection rules:
   - Priority: Alert > Reset > +10% step > Connected; plus LoggedOut and no-data lines.
   - Idle chatter by Mood with no immediate repeat. Every third idle Bubble is a weekly reminder.
   - Hover shows the status summary.
   - Interval comes from `settings.robot.bubbleIntervalMinutes`.
   - About 4 s on screen, 6 s for two lines. Robot View only.
3. **Alerts and toasts** (App), driven by tracker events through a re-added `UsageHub.EventsRaised`:
   - `AlertCrossed`: a WinRT toast when `alerts.toast` is on, plus the Robot `alert` animation and Bubble.
   - `Reset`: `celebrate` and its Bubble, plus a toast only when `alerts.resetToast` is on.
   - Toasts use AUMID `velopack.QuotaBot`, are non-fatal and logged, and never read `ToastNotifier.Setting`.
4. **Velopack** (App):
   - A custom `Program.Main` that calls `VelopackApp.Build().Run()` first.
   - `UpdateService` uses `GithubSource(repoUrl)`, where `repoUrl` comes from the MSBuild property `QuotaBotRepoUrl` stamped into `AssemblyMetadata`. If it's empty, updates are not configured and "Check for updates" stays disabled with the label "Updates not configured".
   - Checks run at start and every 24 h when `updates.autoCheck` is on and the app is installed. Downloads happen in the background.
   - When an update is ready, a "Restart to update" tray item appears and calls `ApplyUpdatesAndRestart`. "Check for updates" checks immediately and reports the result through a tray balloon.
   - The Startup toggle keeps the file name `QuotaBot.lnk`, the same name Velopack's `--shortcuts Startup` creates with `--packTitle QuotaBot`, so there is never a duplicate entry.
5. **Ship** (repo):
   - `build/pack.ps1`, run with Windows PowerShell 5.1: `dotnet publish` win-x64 self-contained, then `vpk pack` with `--packId QuotaBot --packTitle QuotaBot --mainExe QuotaBot.exe --shortcuts StartMenuRoot,Startup`. `vpk` is pinned in `.config/dotnet-tools.json`.
   - `.github/workflows/release.yml`, triggered on `v*` tags:
     1. Build and test.
     2. `vpk download github` to fetch the previous release for deltas.
     3. Pack with `-p:QuotaBotRepoUrl=${{ github.server_url }}/${{ github.repository }}`.
     4. `vpk upload github --publish`.
   - `docs/releasing.md`.
   - Final README Install and Status sections.

## Acceptance criteria

- [x] `dotnet build QuotaBot.slnx -c Release` gives 0 warnings and 0 errors, and `dotnet test QuotaBot.slnx -c Release` is all green. The new tests cover:
  - the animator state machine: priorities, hover hold and release, one-shot completion, Mood variant selection for `hover`/`talk` (chill and sleep use the base strip), and a 125 ms tick;
  - the Bubble engine: event priority, placeholders in both languages, no immediate repeat (with a seeded Random), the weekly reminder every third idle Bubble, the `{other}` conditions, the interval and Off, and the hover summary;
  - resx parity for every Bubble key;
  - alert routing (toast only when enabled, Reset toast off by default, Robot one-shots triggered);
  - `UpdateService` with a fake update manager (not configured, not installed, check now, update ready, restart);
  - Robot device-pixel sizing at 1.0, 1.25, 1.5 and 2.0.
- [x] `QuotaBot.exe --render-snapshots <dir>` also writes Robot frames: one per animation (with mood variants), at 1× and 2×, as `robot-<anim>[@mood]-<scale>x.png`, plus `robot-bubble-<lang>.png` showing an event Bubble. The tech-lead inspects samples.
- [x] `QuotaBot.exe --smoke 15 --settings <temp> --no-claude-spawn --view robot` exits 0. The log shows the Robot animator running, at least one Bubble shown (smoke forces a 5 s idle interval through a `--bubble-every-seconds 5` dev switch), the update check skipped as "not installed", and 0 UNHANDLED.
- [x] `QuotaBot.exe --toast-test --settings <temp>` shows one test toast "QuotaBot test" through the same `ToastService`, logs success or failure without crashing, and exits 0.
- [x] `powershell -ExecutionPolicy Bypass -File build/pack.ps1 -Version 0.1.0` produces `releases/QuotaBot-win-Setup.exe` and `releases/QuotaBot-0.1.0-full.nupkg`, and exits 0. `releases/` and `publish/` are gitignored. Setup is **not** run, because installing on Walter's machine is a manual check.
- [x] `release.yml` parses as YAML and contains the tag trigger, build and test, `vpk download github`, the pack with `QuotaBotRepoUrl`, and `vpk upload github --publish`.
- [x] README: the Install section matches the Setup file name, and Status says "v1 complete". `docs/releasing.md` explains tagging `vX.Y.Z` and setting the repo URL.

## Surroundings survey

- **r2 App structure**:
  - `App.xaml.cs`, run through `StartupGuard`;
  - `Services/UsageHub.cs` + `ClaudePollLoop`;
  - `Services/TrayService.cs` (14 items, rebuilt on language change);
  - `Views/PanelView.xaml` (Strip, Card and the static Robot frame), `Views/WidgetWindow.xaml(.cs)`;
  - `Presentation/*` (Format, ViewModels, Placement with `RobotDip`);
  - `Localization/*.resx` + `Loc`;
  - `Dev/SnapshotRenderer.cs`;
  - `Services/StartupShortcut.cs` (`QuotaBot.lnk` + StartupApproved);
  - `Log`.
- **Core**: `UsageTracker` (Mood, events), `AppSettings` (robot.scale and bubbleIntervalMinutes; alerts.thresholdPercent, toast and resetToast; updates.autoCheck).
- **Composition**:
  - Toasts use the plain WinRT API (M0); the App already sets the process AUMID.
  - Velopack research is in `docs/wayfinder/tickets/006-velopack-wpf-platform.md`; GitHub Releases is the update source.
  - Sprites come from `assets/robot` (r1).
  - Copy comes from `docs/bubble-copy.md`.

## User-stated rules

- Walter: drive to the end without questions.
- Official, local data sources only.
- Never modify `~/.claude/settings.json`, proxy or system settings. Never run the Setup installer, and never touch the real Startup or StartupApproved entries in tests or smoke runs.
- NuGet bypasses the proxy. New packages: `Velopack` in the App and the `vpk` dotnet tool. Nothing else.
- Repo docs are in English, using `CONTEXT.md` vocabulary.

## Decisions made on the user's behalf

- **Two tasks**: `app-r3` and `ship`.
  - `app-r3` (Robot, Bubble, Alerts, Velopack in the App) is coupled through `App.xaml.cs`, `TrayService` and `UsageHub`, so it folds into one task.
  - `ship` (pack script, release workflow, docs and README) only reads project paths and the agreed constants `packId`/`packTitle` `QuotaBot`, `mainExe` `QuotaBot.exe` and MSBuild property `QuotaBotRepoUrl`.
- **Self-contained win-x64 package**, so users never install a .NET runtime. The larger download is offset by Velopack deltas.
- **The update repo URL is a build-time property.** There is no remote yet, so local builds report "Updates not configured" and CI stamps the URL.
- **Bubble space is reserved.** The Robot View has a fixed transparent area for the Bubble above the Robot, so the window never resizes when a Bubble appears. Placement stays stable, and transparent pixels don't take clicks.
- **No Bubble in Strip/Card**: the Bubble belongs to the Robot (`CONTEXT.md`). Alerts in Strip and Card show only through toasts.
- **GPU, integrated graphics and mixed DPI** (M4) can't be measured on this single-monitor machine. They are covered by device-pixel sizing tests at simulated DPIs, and the limitation is recorded.

## Feature-splits and blockers

- **No remote yet**: the actual GitHub release run and installing on a clean account are manual checks for Walter once the repo exists (`docs/releasing.md`). They are not feature-splits.
- **Post-v1 code signing**: out of scope (map).
