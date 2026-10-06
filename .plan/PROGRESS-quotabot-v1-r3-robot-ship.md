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
  - robot smoke 12 s: Bubbles en/zh logged, weekly reminder on the 3rd idle Bubble, "update: not configured", 0 UNHANDLED. Correction: the contract asks for the "not installed" path. A default build has no repo URL, so it logs "not configured". The reviewer proved "not installed" with a scratch build stamped with a repo URL;
  - `--toast-test` (temp settings): "toast shown", with the log in the temp dir;
  - `powershell -File build/pack.ps1 -Version 0.1.0` **without** `-SkipVeloAppCheck`: exit 0, giving `QuotaBot-win-Setup.exe` (78.7 MB), the full nupkg and the portable zip. Setup was not run.
- Incident (info): the coder's first `--toast-test` run wrote its two log lines to the real `%LOCALAPPDATA%\QuotaBot\logs`. It was fixed so the toast test now logs next to its temp settings. Harmless.
- 2026-10-05: review pass 1 came back `changes` with 8 blockers.
  - B1–B5 and part of B8 looped back to app-r3: idle Bubble cut-off, hover Bubble clipped, Mood/Bubble provider set, manifest flags, update balloon. Non-blockers went with them.
  - B6 (manual checks), B7, the rest of B8 and the separate items looped back to ship: releasing.md, removing the skip flag, the release.yml guard, the README tray rows.
  - The tech-lead fixed the B6 evidence wording and the contract's M0–M6 claim, and aligned spec §3.3 and CONTEXT Mood with B3.
- 2026-10-05: loop-back fixes merged: ship 29bf93a (ff1c7fb) and app-r3 4dc04ff. Re-run:
  - build: 0 warnings;
  - tests: Core 77/77, App 166/166;
  - snapshots: 94; the `robot-hover-summary-en` worst-case 3+1-line hover Bubble is fully visible;
  - robot smoke: 0 UNHANDLED, and the first idle Bubble came 6 s after the event Bubble;
  - `pack.ps1 -Version 0.1.0` from a clean `releases/`: Setup.exe 78.7 MB. vpk refuses to re-pack a version that already exists in `releases/`, which is expected; CI starts from the downloaded history.
- 2026-10-06: review pass 2 found all 8 pass-1 blockers fixed and 2 new ones:
  - N-B1: a failed restart-to-update leaves a zombie. Looped back to app-r3.
  - N-B2: `bubble-copy.md` named the stale Provider set. Fixed by the tech-lead.
  - Non-blocker: `release.yml` `gh` failures were masked. Looped back to ship.
  The pass-2 attempt was first cut off by a session rate limit and then retried.
- 2026-10-06: loop-back 2 merged: ship 3263a14 (a3d7fae) and app-r3 4499c4e. Re-run: 0 warnings; Core 77/77, App 167/167; robot smoke clean.

## State

- In flight: none.
- Integration: both tasks are merged, and the acceptance is green.
- Next move: review pass 3; merge into `master`; final report to Walter.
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
- **What**: B3. Mood and the Bubble use the Providers shown in the widget: Connected and not hidden. Toasts still fire for any Connected Provider.
  - **Why**: one Provider set for everything the Robot shows. Hiding a Provider is a presentation choice, but a quota alert still matters.
  - **Evidence**: review pass 1, B3; spec §4.1 ("hidden Providers are omitted").
  - **Alternatives rejected**: Mood over all Connected Providers (that is the panic-with-10%-text bug).
- **What**: REVISED "reserved Bubble space". The band is 104 DIP and the Bubble 260 DIP wide, sized for the worst-case 3-line hover summary.
  - **Why**: the 64 DIP band clipped the hover summary.
  - **Evidence**: review pass 1, B2 (84.7 DIP measured).
  - **Alternatives rejected**: a size-to-content band (the Robot would jump when anchored at the top).
- **What**: REVERSED `-SkipVeloAppCheck`. It is removed.
  - **Why**: its reason no longer holds, because the App integrates Velopack.
  - **Evidence**: B8; the tech-lead's pack without the flag succeeded.
  - **Alternatives rejected**: keeping it as a debug aid (an unused escape hatch).
- **What**: accepted the app-r3 deviation. The B2 measure test's worst case doesn't include per-model labels.
  - **Why**: hover lines only ever use each Provider's Strip Window, which is never per-model.
  - **Evidence**: `BubbleEngine` hover summary uses the Strip Window (spec §3.3 Strip Window rule).
  - **Alternatives rejected**: enlarging the band for a case that can't occur.
