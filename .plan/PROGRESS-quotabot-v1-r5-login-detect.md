# PROGRESS: quotabot-v1-r5-login-detect

Contract: `.plan/quotabot-v1-r5-login-detect.md`. Driver: `/forge`. Delivery: branch `feat/v1-login-detect`, then `master`, then 0.1.2.

## Task table

| Task | Owner | Boundary | Defining test | Status |
|---|---|---|---|---|
| login-detect | detritus-coder (Fullstack, opus) | `src/**`, `tests/**` | App and Core tests in the contract | done (4742efb, merged) |

## Tick log

- 2026-10-07: Walter reported that 0.1.1 doesn't notice `/login` until polling is toggled, and that re-enabling asks for consent again. Log evidence is in the contract. The tech-lead updated spec §3.2 and the README, wrote the contract and spawned 1 coder.
- 2026-10-07: login-detect came back green and was merged. Re-run: 0 warnings; Core 119/119, App 226/226; default-off smoke spawned 0 new claude.exe. The coder's demo test showed CliSignedOut → waiting → credentials trigger → SignedIn → an immediate poll, with exactly one spawn.
- 2026-10-07: review pass 1 came back `changes` with 4 blockers:
  - B1: an AuthUnknown entry ignored SignedOut, skipping the marker auto-disable.
  - B2: the PeriodicTimer's pending tick caused a double poll after sign-in.
  - B3: stale consent wording, and the spec didn't cover the Unknown wait.
  - B4: a parallel `.claude.json` watcher, and the ledger claimed it was consistent with the contract.
  The tech-lead fixed the spec and bubble-copy (the link text drops its ellipsis) and corrected the ledger. B1, B2, B4, the code-comment part of B3, N1–N3 and S1 (the same double-poll in the r2 logout pause) went back to the coder.
- 2026-10-07: loop-back merged (f375fbc). Re-run: 0 warnings; Core 119/119, App 231/231; default-off smoke spawned 0 new claude.exe.
- 2026-10-07: review pass 2 came back **clean**. Merged into `master`; the merged tree is identical to the reviewed tree. Packed 0.1.2: Setup 78.7 MB, plus a 149 KB delta from 0.1.1.

## State

- In flight: none.
- Next move: done. Walter installs 0.1.2.

## Decisions made autonomously

- See the contract's *Decisions made on the user's behalf*: 60 s fallback, 2 s debounce, auth check taken through `SpawnGate`, consent only when `pollingConsentAt` is null.
- **What**: accepted the coder's decisions:
  - no read API on the watcher, pinned by a reflection test;
  - one delay seam;
  - a pending file event stays armed across the fallback;
  - dispose goes through `StopClaudeLoop`;
  - **Why**: consistent with the contract and the r4 guarantees.
  - **Evidence**: the coder's report and the tests.
  - **Alternatives rejected**: none.
- **What**: REVERSED "the sign-in wait has its own `.claude.json` watcher".
  - **Why**: the contract said to extend the existing machinery, and the cache source already forwards `.claude.json` changes to the loop.
  - **Evidence**: review pass 1, B4 (`UsageHub.cs:260` vs `:361`).
  - **Alternatives rejected**: keeping a duplicate watcher.
  - `FileChangeSignal` now watches only the credentials file, so the reflection-tested no-read guarantee still applies to it.
- **What**: poll timing is measured from the last poll, not by a PeriodicTimer. This applies to both the sign-in wait and the r2 logout pause.
  - **Why**: the PeriodicTimer keeps one missed tick pending, which produced back-to-back spawns.
  - **Evidence**: B2 / S1 (scratch timer test: 0 ms return after a 1 s gap).
  - **Alternatives rejected**: recreating the timer on each resume (scattered and easy to miss).
