# PROGRESS: quotabot-v1-r1-foundations

Contract: `.plan/quotabot-v1-r1-foundations.md`. Driver: `/forge` (in-process). Delivery mode: `branch` (`feat/v1-foundations`), because there is no Git remote yet.

## Task table

| Task | Owner | Boundary (files) | Defining test | Status |
|---|---|---|---|---|
| core | detritus-coder (Backend) | `src/QuotaBot.Core/**`, `tests/QuotaBot.Core.Tests/**`, `tools/QuotaBot.Probe/**`, `tools/codex-latest.mjs`, `QuotaBot.slnx` | `tests/QuotaBot.Core.Tests` (xunit) | done (4b5701a, merged 4912551) |
| robot-export | detritus-coder (Backend/tooling) | `tools/robot-export/**`, `assets/robot/**` | `tools/robot-export/export.test.mjs` | done (dc76cae, merged a5cd4c6) |
| m0-spikes | detritus-coder (Fullstack/Windows) | `spikes/**`, `docs/spikes/m0.md` | `spikes/widget --selftest` and `spikes/toast` history check | done (2a2aa54, merged ce29c42) |

## Tick log

- 2026-10-05: wrote the contract and partitioned it into 3 fork-safe tasks (disjoint boundaries, no cross-consumption); spawned 3 coders.

- 2026-10-05: robot-export came back green: 6/6 tests and 14 files. Merged into `feat/v1-foundations` (a5cd4c6). The tests re-ran green on the integration branch, and I visually checked `hover@idle_panic.png`.
- 2026-10-05: core came back green: 51/51 tests, 0 warnings. Merged into `feat/v1-foundations` (4912551) and re-ran the full acceptance on the integration branch: build has 0 warnings and 0 errors; tests 51/51; Probe `--codex-once` is byte-identical to `node tools/codex-latest.mjs` (five_hour 16%, seven_day 12%); robot-export 6/6.
- 2026-10-05: m0-spikes came back:
  - plain WinRT toast delivered (history count 1);
  - CPU at 8 fps is about 0.2–0.5% of one core, with a ~100 MB working set;
  - click-through `--selftest` PASS.
  Merged (ce29c42); slnx grep is empty; build has 0 warnings; tests 51/51. Folded the M0 findings into spec §4.3 (size the Robot in device pixels) and §4.4 (process AUMID, no `Setting` read, non-fatal toast failures). All contract acceptance items are ticked from this evidence.
- 2026-10-05: self-review pass 1 (Opus fallback, because the configured reviewer model needs usage credits) returned `changes` with 7 blockers.
  - Blockers 1–4 and 7, plus 5 non-blockers in core, went back to the core coder (3eff3f4; 64/64 tests).
  - The robot-export test-fidelity items went back to the robot-export coder (ff36779).
  - The tech-lead fixed the contract wording and the spec module status (2c349f2) and recorded the r2 inputs.
  - Merged into 89bc75f and 5614eea. Full acceptance re-run: 0 warnings; 64/64 tests; Codex probe identical; robot 6/6.
- 2026-10-05: self-review pass 2 found the 7 pass-1 blockers fixed and proven, plus 1 new blocker: CodexSource swallowed subscriber exceptions. Looped back to the core coder: separate reader and subscriber errors, add a `RefreshFailed` event, invoke subscribers one by one (31ce05b; 67/67 tests). Merged.

## State

- In flight: none.
- Integration: all 3 tasks are merged into `feat/v1-foundations`, and the full acceptance is green.
- Next move: self-review pass 3 on the final tree; deliver the branch when it is clean.
- Blockers and feature-splits: no Git remote, so a PR is not possible (capability). Rounds r2 (app) and r3 (robot runtime, alerts, ship) are later contracts.

## Decisions made autonomously

- **What**: split v1 into three sequential contracts; this one is r1 (foundations).
  - **Why**: the App consumes the Core API, so a single partition would fold M1–M5 into one oversized task.
  - **Evidence**: `roles/tech-lead` partition rule; `docs/spec.md` §6.
  - **Alternatives rejected**: one giant task (too large for one coder); App tasks built in parallel against an unwritten API (drift and dirty merges).
- **What**: export `hover` and `talk` in Mood variants.
  - **Why**: the brief requires them to follow Mood, and strips are pre-rendered.
  - **Evidence**: `docs/robot-art-brief.md` §4 (hover/talk row).
  - **Alternatives rejected**: runtime tinting (can't change the screen face or the chest light correctly); chill-only (contradicts the brief).
- **What**: on a Provider's first Snapshot, tracking events are baselined silently (no `UsageStep` or `AlertCrossed` for levels already reached).
  - **Why**: otherwise every app start would spam Bubbles and toasts.
  - **Evidence**: the spec's §3.3 events are "crossing" events.
  - **Alternatives rejected**: emitting on start (noisy).
- **What**: the Codex dip rule shows the max within the same Window (`resets_at` within ±60 s) for Codex only.
  - **Why**: spec §3.1.
  - **Evidence**: `docs/spec.md` §3.1.
  - **Alternatives rejected**: applying it to Claude (a Claude limit-reset grant could lower Usage within the same Window).
- **What**: the robot-export acceptance command runs as `node --test "tools/robot-export/*.test.mjs"` instead of `node --test tools/robot-export/`.
  - **Why**: Node 24 resolves a bare directory argument as a module name and fails.
  - **Evidence**: the robot-export coder's report (Node v24.18.0, "Cannot find module"); the glob form passes 6/6 on the integration branch.
  - **Alternatives rejected**: adding a `package.json` test script (more surface for the same check).
- **What**: accepted the core coder's in-brief choices:
  - `Window.KnownLength`;
  - opacity ties round down;
  - undeserialisable but valid JSON goes to `.bad`;
  - a newer `schemaVersion` loads as-is;
  - late-appearing Windows are baselined silently;
  - steps use effective Usage;
  - the dip rule needs both `ResetsAt` values;
  - logged-out does not affect Mood;
  - the IO-error file keeps its cached result;
  - the watcher is created lazily.
  - **Why**: each one is consistent with spec §3, and none changes behaviour the spec states.
  - **Evidence**: the coder's report; `docs/spec.md` §3.1 and §3.3.
  - **Alternatives rejected**: none needed a re-spawn.
- **What**: applied the spike's proposed spec edits to §4.3 and §4.4.
  - **Why**: these are measured platform facts that the r2/r3 contracts must build on.
  - **Evidence**: `docs/spikes/m0.md` (toast runs 1–4; DPI 1.5×).
  - **Alternatives rejected**: leaving the spec stale until r2 (r2's coders would rediscover the issue).
- **Incident (info)**: the toast spike left a per-user notification-settings registry entry for the AUMID `QuotaBot.Spike`. It is harmless, outside the repo, and was not removed by the spike because of its boundary. Reported to Walter.
- **What**: re-spawned the reviewer on Opus after the configured reviewer model hit its usage-credit limit.
  - **Why**: per the `roles/reviewer` in-session model-limit fallback.
  - **Evidence**: HTTP 429 "Fable 5 requires usage credits" on the first spawn.
  - **Alternatives rejected**: skipping review (forbidden); waiting for credits (stalls delivery).
- **What**: CodexSource error semantics.
  - `LastError` holds reader errors only.
  - The new `RefreshFailed` event carries both reader and subscriber exceptions.
  - Subscribers are invoked one at a time.
  - `Latest` advances even when a subscriber throws.
  - **Why**: the App needs a push signal to log failures (spec §8 "degrade with a log entry"), and `Latest` is the source of truth.
  - **Evidence**: review pass 2 blocker (`CodexSource.cs:100,110,113-118`).
  - **Alternatives rejected**: advancing `Latest` only after every handler succeeds (one buggy handler would block the data for all of them).
