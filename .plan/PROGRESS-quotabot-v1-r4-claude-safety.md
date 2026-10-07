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
- 2026-10-07: review pass 1 came back `changes` with 3 blockers.
  - The default-off path was confirmed safe.
  - B1: the post-check could be skipped through a throwing read or a cancel mid-spawn.
  - B2: the intro balloon wasn't gated by the reminder condition.
  - B3: claims were overstated.
  - The tech-lead fixed the docs (settings v2 heading, consent rule, the polling-on no-data copy, the `{minutes}` consent copy).
  - Looped back to the coder: B1, B2, 5 non-blockers and 3 of the separate items (no-data copy, account switch, Probe). Also "don't kill an in-flight spawn" (separate #3).
- 2026-10-07: loop-back merged (4ce14f5). Re-run: 0 warnings; Core 107/107, App 196/196; default-off smoke spawned 0 new claude.exe, 0 UNHANDLED.

- 2026-10-07: review pass 2. All pass-1 fixes were confirmed. 2 new blockers: overlapping spawns, and `TryRead` throwing on an out-of-range `fetchedAtMs`. Looped back, together with the in-flight marker and the unreadable-state skip.
- 2026-10-07: loop-back 2 merged (5311186, 16f3622). Re-run: 0 warnings; Core 114/114, App 201/201; default-off smoke spawned 0 new claude.exe. The coder's marker-startup smoke took the SignedOut branch: auto-disable, toast, marker removed.
- 2026-10-07: review pass 3. The pass-2 fixes were confirmed, and no `/usage` spawn path exists while polling is off. One small blocker: the marker check could start `claude auth status` while polling was off. Looped back with 5 small items; the coder fixed them in 3449145, which is now merged. Re-run:
  - build: 0 warnings;
  - tests: Core 116/116, App 208/208;
  - smoke: default-off plus a marker with polling off, both without `--no-claude-spawn`. 0 new claude.exe, 0 auth-status lines, and the marker was kept.
- 2026-10-07: confirmation pass 4 came back **clean**. The 3 small in-change items were fixed by the coder in f599eaf and merged: paused notice after a toggle, no misleading WARN, a single auto-disable. Re-run: 0 warnings; Core 117/117, App 210/210; default-off smoke spawned 0 new claude.exe.
- 2026-10-07: the final confirmation found that deleting the marker inside the gate (an item suggested by the reviewer) reopened the exit window. It was reverted to marker-until-handled, with a static `SignOutReported` flag preventing the double auto-disable (3f0c6be, merged). Re-run: 0 warnings; Core 118/118, App 210/210; default-off smoke spawned 0 new claude.exe.
- 2026-10-07: the confirmation of 3f0c6be came back **clean**. Fixed one cosmetic non-blocker: the marker-route pre-check also sets the flag (110f178, merged). Re-run: 0 warnings; Core 119/119, App 210/210; default-off smoke spawned 0 new claude.exe.
- 2026-10-07: the merge into `master` matched the reviewed tree (0 files differ). Packed 0.1.1 (Setup 78.7 MB, plus a 177 KB delta from 0.1.0). Measured after Walter's `/login`: `claude auth status` while signed in made 0 TCP connections in 3 runs. The expired-token state is still not measurable on demand.

## State

- In flight: none.
- Next move: done. Walter installs 0.1.1; first-week log review.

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

- **What**:
  - Separate items #1 (no-data copy while polling is on), #2 (account switch), #3 (don't kill an in-flight spawn on cancel) and #4 (Probe) are fixed in this round rather than deferred.
  - #5 (is `claude auth status` local with an expired token?) is a measurement to take after Walter's next `/login`, once the token is in a known state.
  - **Why**: #1–#4 are in scope and touch the safety path. #5 can't be measured while the CLI is signed out.
  - **Evidence**: review pass 1, separate-issue items 1–5.
  - **Alternatives rejected**: deferring #3 (killing the CLI mid-refresh is a plausible logout cause).
- **What**: `polling: true` requires `pollingConsentAt`. A hand edit without consent is reset to false, with a WARN.
  - **Why**: consent must not be bypassable.
  - **Evidence**: review non-blocker 3.
  - **Alternatives rejected**: documenting a file edit as consent.
- **What**: accepted the loop-back decisions:
  - catch-and-convert in the poller instead of try/finally;
  - a failed state read in the loop doesn't count as a logout;
  - `SettingsService` exposes `LoadWarnings`;
  - a live reload writes corrected values back;
  - `ClaudeAuthStatus` also never kills on cancel.
  - **Why**: each one strengthens the guarantee that the post-check always reaches the hub.
  - **Evidence**: the coder's report and the tests.
  - **Alternatives rejected**: none.

- **What**:
  - A process-wide spawn gate (`ClaudeUsagePoller.SpawnGate`) is held from the pre-check through the post-check.
  - An in-flight marker file is resolved at startup with a local auth check.
  - `TryRead` can never throw.
  - An unreadable state skips one interval.
  - **Why**: review pass 2 found overlapping spawns after "no kill on cancel" (B1) and a throwing `TryRead` (B2). Exiting the app mid-spawn lost the post-check.
  - **Evidence**: review pass 2.
  - **Alternatives rejected**: awaiting the old loop task (fragile across reconfigure paths).
- **What**: ran a 4th review pass despite the 3-iteration guideline.
  - **Why**: each pass found a different, newly introduced finding rather than a persisting one, and this round's purpose is safety.
  - **Evidence**: pass 1 (post-check skippable), pass 2 (overlap and throw), pass 3 (marker check while off).
  - **Alternatives rejected**: shipping with a known broken promise.
- **What**: keep the in-flight marker until the hub has handled the sign-out, and use an in-memory flag (`SignOutReported`) to stop a second auto-disable.
  - **Why**: the safety guarantee (the auto-disable survives an exit mid-hop) outranks a cosmetic duplicate toast.
  - **Evidence**: final confirmation blocker (`ClaudeUsagePoller.cs:158-161`).
  - **Alternatives rejected**: deleting the marker in the gate (reopens the window); accepting the duplicate toast (avoidable at low cost).

## Incidents

- 2026-10-06, error: the installed v1 0.1.0 with polling on by default ran one `/usage` spawn. During it, `.credentials.json` was rewritten and the standalone CLI ended signed out. Probable upstream cause: #95822.
  - The App also hid Claude when no Snapshot existed, so the user saw "no Claude Code".
  - Root process cause: the soak (2.5 h with fresh tokens) didn't cover token expiry. Resolved by ticket 020.
