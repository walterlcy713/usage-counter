# PROGRESS: quotabot-v1-r4-claude-safety

Contract: `.plan/quotabot-v1-r4-claude-safety.md`. Driver: `/forge`. Delivery: branch `feat/v1-claude-safety`, then `master` after a clean review, then re-pack 0.1.1.

## Task table

| Task | Owner | Boundary | Defining test | Status |
|---|---|---|---|---|
| claude-safety | detritus-coder (Fullstack, opus) | `src/**`, `tests/**` | Core + App tests listed in the contract, plus snapshots and smoke runs | in_progress |

## Tick log

- 2026-10-07: incident analysis and Walter's decision (ticket 020).
  - The tech-lead updated spec §3.2, settings.md v2, bubble-copy §4, CONTEXT and README.
  - Wrote this contract and spawned 1 coder.

## State

- In flight: claude-safety.
- Next move: integrate, run acceptance, self-review loop, merge into `master`, re-pack 0.1.1.

## Decisions made autonomously

- See the contract's *Decisions made on the user's behalf*.
- **What**: dropped the "pass proxy env to the spawn" idea.
  - **Why**: network sampling showed `claude.exe` already routes to Anthropic only via the droplet, using its `settings.json` env.
  - **Evidence**: on 2026-10-07, two netstat-sampled runs with and without proxy env both showed only `100.105.152.111:8888`.
  - **Alternatives rejected**: injecting the proxy (unnecessary, and machine-specific).

## Incidents

- 2026-10-06, error: the installed v1 0.1.0 with polling on by default ran one `/usage` spawn. During it, `.credentials.json` was rewritten and the standalone CLI ended signed out. Probable upstream cause: #95822.
  - The App also hid Claude when no Snapshot existed, so the user saw "no Claude Code".
  - Root process cause: the soak (2.5 h with fresh tokens) didn't cover token expiry. Resolved by ticket 020.
