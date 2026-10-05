# PROGRESS: quotabot-v1-r2-app

Contract: `.plan/quotabot-v1-r2-app.md`. Driver: `/forge` (in-process). Delivery: branch `feat/v1-app`, merged into `master` after a clean self-review (Walter: "直接開始到尾").

## Task table

| Task | Owner | Boundary | Defining test | Status |
|---|---|---|---|---|
| app | detritus-coder (Fullstack) | `src/QuotaBot.App/**`, `tests/QuotaBot.App.Tests/**`, `src/QuotaBot.Core/Claude/ClaudePaths.cs`, `src/QuotaBot.Core/Claude/ClaudeUsageCommand.cs`, `tests/QuotaBot.Core.Tests/ClaudeTests.cs`, `QuotaBot.slnx` | `tests/QuotaBot.App.Tests` + `--render-snapshots` + `--smoke` | done (ce118a9..d39c89b, merged d5ad85f) |
| hygiene | detritus-coder (Backend) | `.github/workflows/ci.yml`, `README.md`, `LICENSE` | YAML parse + README content checks | done (14f4a0a, merged 478e0ab) |

## Tick log

- 2026-10-05: r1 merged into `master` (75eca61). Wrote the r2 contract and spawned 2 coders.
- 2026-10-05: hygiene came back green (PyYAML parse; README has the required strings). Merged (478e0ab).
- 2026-10-05: app came back green. Merged (d5ad85f). Tech-lead re-ran the acceptance on the integration branch:
  - build: 0 warnings, 0 errors;
  - tests: Core 70/70, App 63/63;
  - `--render-snapshots`: 56 PNGs; inspected 4 (Card dark en, Strip light zh-Hant, Card light zh-Hant with ⏳, Strip `7d · 5d2h`), all matching the Rings prototype;
  - `--smoke 15`: Codex and Claude (cache) connected, the tray created, a live Codex append picked up, clean shutdown, 0 UNHANDLED;
  - second instance: exit 0 in 234 ms, logging `show requested` and `already running, signalled`.

## State

- In flight: none.
- Integration: `feat/v1-app` has both tasks merged, and the acceptance is green.
- Next move: self-review loop on `master..feat/v1-app`; merge into `master`; then r3.
- Blockers and feature-splits: no remote (capability). r3 is the next contract.

## Decisions made autonomously

- **What**: Walter's instruction "後面D工序唔洗問我，直接開始到尾" (no more questions, drive to the end) is treated as authorisation to merge each clean round into `master` and continue straight into r3.
  - **Why**: an explicit instruction.
  - **Evidence**: chat, 2026-10-05.
  - **Alternatives rejected**: pausing for merge approval.
- **What**: the r2 decisions are listed in the contract's *Decisions made on the user's behalf*: a single App task, `net10.0-windows10.0.19041.0`, no MVVM framework, `.resx` + `Loc`, a minimal file logger, no acrylic blur, a custom `UsageRing`, snapshot and smoke dev modes, and a disabled "Check for updates".
- **What**: accepted the app coder's in-brief choices:
  - the tray icon goes through `Icon` (an in-memory .ico) instead of `IconSource`;
  - a shared `PanelView` serves both the widget and the snapshots;
  - `Format` takes an injected `Loc`;
  - extra resx keys;
  - a logged-out Claude stays Connected so the /login notice shows;
  - `SetWindowPos` handles pixel placement;
  - `SettingsService` raises immediately and saves after a debounce;
  - single-instance names come from a SHA-256 of the settings path.
  - **Why**: each one serves the contract or spec, and the icon change fixes a real exception from H.NotifyIcon's `IconSource` with non-URI images.
  - **Evidence**: the coder's report; the smoke logs show no UNHANDLED.
  - **Alternatives rejected**: none.
