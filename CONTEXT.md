# UsageCounter

An always-on-top Windows desktop widget showing how much of each AI coding tool's plan quota the user has consumed, so they can pace their work against limits.

## Language

**Provider**:
An AI coding tool whose plan quota the widget tracks — currently Claude Code, Codex, Antigravity Gemini, and Antigravity Claude.
_Avoid_: Service, tool, app, backend

**Connected**:
A Provider the widget can observe Usage for. Codex is Connected when its data folder exists. Claude Code is Connected when its global state file (`.claude.json`) has a signed-in account; its Usage then comes from Claude Code's own cache, refreshed by Claude usage polling only if the user turned that on. Antigravity Gemini and Antigravity Claude are Connected automatically when `agy usage --json` reports their quota pools.
_Avoid_: Linked, enabled, installed

**Claude usage polling**:
The opt-in behaviour, off by default, in which the widget runs Claude Code's `/usage` command when Claude Code's own cache is stale, so Claude Usage stays current even for users who never run `/usage` themselves.
_Avoid_: Scraping, sync, refresh

**Usage**:
The percentage of a Provider's plan quota consumed within one Window. Not token counts, not cost.
_Avoid_: Tokens, spend, consumption

**Window**:
A quota period with its own Usage and reset time, identified by its length (e.g. 5-hour, 7-day). Quotas are per account, so one Window covers every surface that signs into that account.
_Avoid_: Period, bucket, limit

**Reset**:
The moment a Window's Usage returns to zero.
_Avoid_: Renewal, refill

**Snapshot**:
A Provider's Usage for all its Windows as observed at one instant, with the time it was observed.
_Avoid_: Reading, sample, status

**Stale**:
A Snapshot old enough that its Usage may no longer be accurate. A Snapshot whose Window has passed its Reset is not Stale but expired — its Usage is known to be zero.
_Avoid_: Outdated, old

**Alert**:
A notification raised when a Window's Usage crosses a user-set threshold.
_Avoid_: Warning, alarm

## Presentation

**Strip**:
The compact widget — one concentric dual-ring pill per Provider (outer ring = 5h, inner ring = weekly), expanding a detail footer on hover.
