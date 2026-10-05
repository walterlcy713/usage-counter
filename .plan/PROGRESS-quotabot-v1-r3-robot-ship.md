# PROGRESS: quotabot-v1-r3-robot-ship

Contract: `.plan/quotabot-v1-r3-robot-ship.md`. Driver: `/forge` (in-process). Delivery: branch `feat/v1-robot-ship`, merged into `master` after a clean self-review (Walter: drive to the end).

## Task table

| Task | Owner | Boundary | Defining test | Status |
|---|---|---|---|---|
| app-r3 | detritus-coder (Fullstack, opus) | `src/QuotaBot.App/**`, `tests/QuotaBot.App.Tests/**` | App.Tests (animator, bubble engine, alerts, update service, resx parity) + snapshot/smoke/toast-test | done (a1ac520, 8e3aa40, merged 08bd8e1) |
| ship | detritus-coder | `build/**`, `.config/dotnet-tools.json`, `.github/workflows/release.yml`, `docs/releasing.md`, `README.md`, `.gitignore` | `build/pack.ps1` produces Setup + nupkg; YAML parse | done (a266639, merged) |

## Tick log

- 2026-10-05: r2 merged into `master`. Wrote the r3 contract (drafted while r2 was in review) and spawned 2 coders.
- 2026-10-05: ship came back (a266639; vpk 1.2.161 pinned). Its sandbox blocked PowerShell, so the coder proved the steps from Bash: `QuotaBot-win-Setup.exe` (78.5 MB), the full nupkg and the portable zip. Merged. `pack.ps1` itself will run under PowerShell once app-r3 lands.
- 2026-10-05: app-r3 came back green and was merged (08bd8e1). Tech-lead acceptance re-run:
  - build: 0 warnings, 0 errors;
  - tests: Core 77/77, App 143/143;
  - snapshots: 92; inspected `robot-bubble-zh-Hant` and `robot-hover-2x`;
  - robot smoke 12 s: Bubbles en/zh logged, weekly reminder on the 3rd idle Bubble, "update: not configured", 0 UNHANDLED;
  - `--toast-test` (temp settings): "toast shown", with the log in the temp dir;
  - `powershell -File build/pack.ps1 -Version 0.1.0` **without** `-SkipVeloAppCheck`: exit 0, giving `QuotaBot-win-Setup.exe` (78.7 MB), the full nupkg and the portable zip. Setup was not run.
- Incident (info): the coder's first `--toast-test` run wrote its two log lines to the real `%LOCALAPPDATA%\QuotaBot\logs`. It was fixed so the toast test now logs next to its temp settings. Harmless.

## State

- In flight: none.
- Integration: both tasks are merged, and the acceptance is green.
- Next move: self-review loop, merge into `master`, then the final report to Walter.
- Blockers and feature-splits: no remote, so the release run and the clean-account install are manual checks for Walter (`docs/releasing.md`).

## Decisions made autonomously

- See the contract's *Decisions made on the user's behalf*:
  - two tasks;
  - a self-contained win-x64 package;
  - the repo URL as the MSBuild property `QuotaBotRepoUrl`;
  - reserved Bubble space;
  - no Bubble in Strip or Card;
  - M4 GPU checks replaced by simulated-DPI tests.
- **What**: the startup-toggle file name is `QuotaBot.lnk`, matching Velopack `--packTitle QuotaBot`, so there is only one Startup entry.
  - **Why**: this settles the deferred r2 separate-issue item.
  - **Evidence**: r2 ledger; ticket 006 (Velopack `--shortcuts Startup`).
  - **Alternatives rejected**: suppressing Velopack's Startup shortcut (its update would then never maintain it).
- **What**: accepted `pack.ps1 -SkipVeloAppCheck` as an opt-in switch, off by default and never passed in `release.yml`.
  - **Why**: `vpk pack` refuses an App without `VelopackApp.Build().Run()`. The switch lets packaging be verified independently, and a real release still fails loudly if Velopack integration is missing.
  - **Evidence**: the ship coder's report (vpk FTL message; the flag is accepted by vpk 1.2.161).
  - **Alternatives rejected**: always skipping (would hide a broken updater).
- **What**: accepted the app-r3 coder's in-brief choices:
  - the Bubble sits at the bottom of the reserved band, touching the Robot;
  - LoggedOut ranks after Connected;
  - one-shots and event Bubbles only while the Robot View shows, while toasts fire in any View (spec §4.4);
  - loops restart at frame 0;
  - the robot status log line is at DEBUG outside smoke;
  - the update loop runs only when configured and installed, and skips checks while ReadyToRestart;
  - a 4 px click/drag threshold;
  - `{other}` compares the other Provider's Strip Window.
  - **Why**: each one is consistent with the spec and bubble-copy rules.
  - **Evidence**: the coder's report; the smoke log.
  - **Alternatives rejected**: none.
