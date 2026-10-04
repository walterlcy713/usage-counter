---
id: 003
title: How does Claude Code on Windows run statusLine, and can a hook chain an existing one?
labels: [wayfinder:research]
parent: map
status: closed
assignee: Claude (research agent)
blocked_by: []
---

## Question

On Windows, how does Claude Code (2.1.x) execute a `statusLine` command — which shell (Git Bash / cmd / PowerShell), working directory, quoting rules, timeout, `refreshInterval`/`padding` interplay, and what it does with stderr, exit codes and multi-line output? Given that, can a small hook exe set as `statusLine.command` transparently chain a user's original command (pass stdin through, print its stdout unchanged, survive the original failing or being slow) without visible change to the user's status line? Also: how should a Connect step safely edit `settings.json` (user vs project vs managed settings precedence, `CLAUDE_CONFIG_DIR`, concurrent edits by Claude Code itself)?

## Context

Findings: `docs/research/windows-statusline-chaining.md` on branch `research/windows-statusline-chaining`.

## Resolution

Full findings are in `docs/research/windows-statusline-chaining.md` on branch `research/windows-statusline-chaining`. They draw on the docs, issues, the 2.1.216 binary and local spawn tests.

**How Claude Code runs the command**
- It runs `bash.exe -c` when Git Bash is found, through `CLAUDE_CODE_GIT_BASH_PATH`, Program Files or PATH. Otherwise it uses pwsh or powershell `-Command`. There is no shell option.
- The command runs in the session's cwd with Claude Code's environment, plus `CLAUDE_PROJECT_DIR`, `COLUMNS` and `LINES`.
- Runs are debounced at 300 ms. A newer run kills the in-flight one with `taskkill /T /F`. There is no real timeout.
- Exit code 0 means stdout is trimmed and split into rows. Any other exit code, or empty output, gives a blank line. stderr shows only under `--debug`.

**Chaining an existing command**
- Chaining is feasible and tested byte-identical against Walter's real command. The hook must:
  - be a fast-starting (NativeAOT) exe;
  - put its child in a Job Object;
  - pass stdin and stdout through as raw bytes and preserve the exit code;
  - write the Snapshot first and swallow errors from that.
- The command form that works in both shells: `~/AppData/Local/QuotaBot/<dir>/QuotaBot.Hook.exe --chain <base64url>`. Backslash paths fail silently under bash, and quoted paths are not run under PowerShell 5.1.

**Connect and Disconnect**
- **Connect**: strict parse, back up, change only `statusLine.command`, replace atomically, then re-check. Settings hot-reload, so no restart is needed. A rare lost update is possible because Claude Code rewrites the file from its cache.
- **Disconnect**: restore only if the command is still ours.
- A project or local `statusLine`, an untrusted folder or a managed hook policy means that session reports no Usage.

**Design implications**
- The hook must not live in Velopack's replaceable `current\` folder.
- Connecting a user who had no status line hides most footer hints.

**Open**
- Re-check behaviour on the target Claude Code version.
- CRLF rendering.
- A fallback for users whose HOME is not USERPROFILE.
- `CLAUDE_CONFIG_DIR` set only in a shell is invisible to QuotaBot, so Connect should let the user pick the folder.
