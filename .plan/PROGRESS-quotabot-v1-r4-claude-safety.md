# PROGRESS: quotabot-v1-r4-claude-safety

Contract: `.plan/quotabot-v1-r4-claude-safety.md`. Driver: `/forge`. Delivery: branch `feat/v1-claude-safety`, then `master` after a clean review, then re-pack 0.1.1.

## Task table

| Task | Owner | Boundary | Defining test | Status |
|---|---|---|---|---|
| claude-safety | detritus-coder (Fullstack, opus) | `src/**`, `tests/**` | Core + App tests listed in the contract, plus snapshots and smoke runs | done (21a3c16..c62cdf1, merged) |

## Tick log

- 2026-10-07: incident analysis and Walter's decision (ticket 020).
  - The tech-lead updated spec §3.2, settings.md v2, bubble-copy §4, CONTEXT and README.
  - Wrote this contract and spawned 1 coder.
- 2026-10-07: claude-safety came back green. Merged. Tech-lead re-run:
  - build: 0 warnings;
  - tests: Core 101/101, App 185/185;
  - snapshots: 110; inspected the zh consent dialog and the en stale-hint Card;
  - default-off smoke **without** `--no-claude-spawn`: 0 new claude.exe PIDs, 0 poll lines, reminder active, intro balloon shown once.

## State

- In flight: none.
- Next move: self-review loop; merge into `master`; re-pack 0.1.1.

## Decisions made autonomously

- See the contract's *Decisions made on the user's behalf*.
- **What**: dropped the "pass proxy env to the spawn" idea.
  - **Why**: network sampling showed `claude.exe` already routes to Anthropic only via the droplet, using its `settings.json` env.
  - **Evidence**: on 2026-10-07, two netstat-sampled runs with and without proxy env both showed only `100.105.152.111:8888`.
  - **Alternatives rejected**: injecting the proxy (unnecessary, and machine-specific).

- **What**: accepted the coder's deviations.
  - Auth-status parsing: `loggedIn:false` means SignedOut regardless of the exit code. The real CLI exits 1 when signed out, so the brief's "non-zero means Unknown" would never detect a sign-out. It uses `--json`.
  - The Probe-compatible poller constructor, which now has the safety checks wired in.
  - CliNotFound comes from the `cliAvailable` delegate, before any auth check.
  - The post-check outcome overrides the command outcome, keeping the original in `Detail`.
  - Cache-read logging at DEBUG.
  - The no-snapshot block shows `/usage` in the Strip.
  - A separate Claude Strip ⏳.
  - Consent: Cancel is the default button, a tray turn-off keeps the consent, and only the dark-theme snapshot is rendered.
  - **Why**: deviation 1 is required for the safeguard to work at all. The others are consistent with ticket 020 and spec §3.2.
  - **Evidence**: the coder's report (real `claude auth status` exits 1 with `loggedIn:false`).
  - **Alternatives rejected**: none.

## Incidents

- 2026-10-06, error: the installed v1 0.1.0 with polling on by default ran one `/usage` spawn. During it, `.credentials.json` was rewritten and the standalone CLI ended signed out. Probable upstream cause: #95822.
  - The App also hid Claude when no Snapshot existed, so the user saw "no Claude Code".
  - Root process cause: the soak (2.5 h with fresh tokens) didn't cover token expiry. Resolved by ticket 020.
