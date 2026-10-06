# QuotaBot

An always-on-top Windows desktop widget showing how much of each AI coding tool's plan quota the user has consumed, so they can pace their work against limits.

## Language

**Provider**:
An AI coding tool whose plan quota the widget tracks — currently Claude Code and Codex.
_Avoid_: Service, tool, app, backend

**Connected**:
A Provider the widget can observe Usage for. Codex is Connected when its data folder exists. Claude Code is Connected when its global state file (`.claude.json`) has a signed-in account; its Usage then comes from Claude Code's own cache, refreshed by Claude usage polling only if the user turned that on.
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

**View**:
One of the widget's mutually exclusive presentations: Strip, Card, or Robot.
_Avoid_: Mode, skin, layout

**Strip**:
The minimal View — one line per Provider showing its 5-hour Usage and time to Reset.
_Avoid_: Bar, compact mode

**Card**:
The detailed View — every Window of every Provider, each with its Usage, time to Reset, and Snapshot age.
_Avoid_: Panel, dashboard

**Robot**:
The mascot View — an animated character whose Mood reflects Usage, revealing numbers only in a Bubble.
_Avoid_: Pet, mascot, assistant, avatar

**Mood**:
The Robot's emotional state, derived from the highest 5-hour-Window Usage across the Connected Providers the user hasn't hidden. Longer Windows reach the user through Bubbles and Alerts, not Mood.
_Avoid_: Status, state, emotion

**Bubble**:
A speech bubble the Robot shows, on hover or on its own, to convey Usage in words.
_Avoid_: Tooltip, popup, balloon
