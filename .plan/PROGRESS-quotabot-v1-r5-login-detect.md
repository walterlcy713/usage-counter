# PROGRESS: quotabot-v1-r5-login-detect

Contract: `.plan/quotabot-v1-r5-login-detect.md`. Driver: `/forge`. Delivery: branch `feat/v1-login-detect`, then `master`, then 0.1.2.

## Task table

| Task | Owner | Boundary | Defining test | Status |
|---|---|---|---|---|
| login-detect | detritus-coder (Fullstack, opus) | `src/**`, `tests/**` | App and Core tests in the contract | done (4742efb, merged) |

## Tick log

- 2026-10-07: Walter reported that 0.1.1 doesn't notice `/login` until polling is toggled, and that re-enabling asks for consent again. Log evidence is in the contract. The tech-lead updated spec §3.2 and the README, wrote the contract and spawned 1 coder.
- 2026-10-07: login-detect came back green and was merged. Re-run: 0 warnings; Core 119/119, App 226/226; default-off smoke spawned 0 new claude.exe. The coder's demo test showed CliSignedOut → waiting → credentials trigger → SignedIn → an immediate poll, with exactly one spawn.

## State

- In flight: none.
- Next move: review loop, merge, pack 0.1.2.

## Decisions made autonomously

- See the contract's *Decisions made on the user's behalf*: 60 s fallback, 2 s debounce, auth check taken through `SpawnGate`, consent only when `pollingConsentAt` is null.
- **What**: accepted the coder's decisions:
  - no read API on the watcher, pinned by a reflection test;
  - one delay seam;
  - a pending file event stays armed across the fallback;
  - dispose goes through `StopClaudeLoop`;
  - the sign-in wait is separate from the `LoggedOut` pause.
  - **Why**: consistent with the contract and the r4 guarantees.
  - **Evidence**: the coder's report and the tests.
  - **Alternatives rejected**: none.
