# PROGRESS: quotabot-v1-r1-foundations

Contract: `.plan/quotabot-v1-r1-foundations.md`. Driver: `/forge` (in-process). Delivery mode: `branch` (`feat/v1-foundations`), because there is no Git remote yet.

## Task table

| Task | Owner | Boundary (files) | Defining test | Status |
|---|---|---|---|---|
| core | detritus-coder (Backend) | `src/QuotaBot.Core/**`, `tests/QuotaBot.Core.Tests/**`, `tools/QuotaBot.Probe/**`, `tools/codex-latest.mjs`, `QuotaBot.slnx` | `tests/QuotaBot.Core.Tests` (xunit) | in_progress |
| robot-export | detritus-coder (Backend/tooling) | `tools/robot-export/**`, `assets/robot/**` | `tools/robot-export/export.test.mjs` | in_progress |
| m0-spikes | detritus-coder (Fullstack/Windows) | `spikes/**`, `docs/spikes/m0.md` | `spikes/widget --selftest` and `spikes/toast` history check | in_progress |

## Tick log

- 2026-10-05: wrote the contract and partitioned it into 3 fork-safe tasks (disjoint boundaries, no cross-consumption); spawned 3 coders.

## State

- In flight: core, robot-export, m0-spikes.
- Integration: not started (`feat/v1-foundations` will branch from `main`).
- Next move: wait for coders; then integrate sequentially in the order core → robot-export → m0-spikes, running the full acceptance after each merge.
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
