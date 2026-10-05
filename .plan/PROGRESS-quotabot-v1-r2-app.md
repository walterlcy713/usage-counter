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
- 2026-10-05: self-review pass 1 (Opus fallback) returned `changes` with 7 blockers. Looped back:
  - to app: startup zombie; destructive reload to `.bad`; Connected per spec §3.2; logout→/login race; Sonnet label truncation; dead members; plus the non-blockers and the Task-Manager startup drift.
  - to hygiene: README accuracy.
- 2026-10-05: the loop-back fixes are merged: hygiene fc7391d (35189bb); app 53aa13f and edfd7fc (c3e94dc). Re-ran the acceptance: 0 warnings; Core 77/77, App 86/86; 56 snapshots; clean smoke; 0 UNHANDLED. No leftover processes.
- 2026-10-05: review pass 2 found every pass-1 finding fixed. It raised 3 new blockers:
  - P2-1: the `.bad` notice was re-logged on every settings change.
  - P2-2: spawns were unbounded while logged out.
  - P2-3: the StartupApproved encoding was unverified.
  - P2-1, P2-2 and 6 non-blockers looped back to app. The tech-lead cleared P2-3 with evidence and fixed the docs wording (`docs/settings.md`, spec §5).
- 2026-10-05: loop-back 2 merged (8be2b06 in fb8983b; indent fix c88266c). Re-run: 0 warnings, Core 77/77, App 88/88, 64 snapshots. The logged-out scenario was checked visually, and the empty test registry parent was removed.
- 2026-10-05: review pass 3 came back **clean**. I applied its one in-change non-blocker, the contract's snapshot count. Watch item for the first week of real use (spec §8): if a logged-out `/usage` spawn itself writes `.claude.json`, the pause becomes one spawn every 5 minutes. That is bounded and within spec §3.2.

## State

- In flight: none.
- Integration: `feat/v1-app` has both tasks merged, and the acceptance is green.
- Next move: confirm the doc-only delta with the reviewer; merge into `master`; then r3.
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
- **What**: REVERSED the app coder's "logged-out Claude stays Connected". `NotLoggedIn` (no account) means not Connected, per spec §3.2. The `LoggedOut` outcome (account present) stays Connected and shows a notice-only block even with no Snapshot.
  - **Why**: the reviewer showed it redefined a `CONTEXT.md` term and didn't even deliver the notice at cold start.
  - **Evidence**: review pass 1, blocker 4.
  - **Alternatives rejected**: amending the spec (the spec's definition is sound).
- **What**: every `zh-*` UI culture, including Simplified, resolves to 繁中 under `language: system`.
  - **Why**: v1 ships only en and zh-Hant, and a Simplified-Chinese reader reads 繁中 more easily than English.
  - **Evidence**: `Loc.cs:47`; spec §1 (two languages).
  - **Alternatives rejected**: mapping zh-Hans to English.
- **What**: the Startup toggle also honours Task Manager's StartupApproved disable flag, so the docs/settings.md "can't drift" claim holds.
  - **Why**: the reviewer showed drift.
  - **Evidence**: review pass 1, separate-issue item 1.
  - **Alternatives rejected**: editing the doc to admit the drift (the fix is small and in scope).
- **What**: Velopack's own `--shortcuts Startup` link versus the App's `QuotaBot.lnk` toggle is settled in the r3 contract.
  - **Why**: it depends on Velopack's shortcut naming and target.
  - **Evidence**: review pass 1, separate-issue item 3.
  - **Alternatives rejected**: guessing now.
- **What**: accepted the app coder's loop-back decisions:
  - smoke runs use a private `Software\QuotaBotSmoke\StartupApproved` key;
  - SentToModel stays sticky for the session;
  - Claude Snapshots are applied only while Claude is Connected.
  - **Why**: consistent with spec §3.2 and the safety rules.
  - **Evidence**: the coder's report.
  - **Alternatives rejected**: none.
- **What**: P2-3 is cleared. The StartupApproved encoding is 12 bytes; `02` + zeros means enabled, and an odd first byte (`03…`) means disabled.
  - **Why**: ground truth from this machine.
  - **Evidence**: a read-only `reg query HKCU\…\StartupApproved\Run` shows 14 enabled entries, each `020000000000000000000000`, and Task-Manager-disabled "Docker Desktop" as `030000000000000000000000`. `StartupFolder` uses the same value format. No QuotaBot entry was read or written.
  - **Alternatives rejected**: asking Walter to toggle Task Manager manually (unnecessary given the evidence).
- **What**: P2-2 design.
  - During logout, a state-file event first re-reads the cache off the UI thread; a cache refreshed after the logout means resume without a spawn.
  - Otherwise there is at most one spawn per `max(5 min, pollInterval/3)`, with events coalesced.
  - **Why**: spec §3.2 minimum interval, and §8 logout risk (spawns must stay rare).
  - **Evidence**: review pass 2, P2-2.
  - **Alternatives rejected**: waiting the full interval (a fresh login would go unnoticed for 15 min); resuming only on an account change (a re-login with the same account doesn't change the uuid).
