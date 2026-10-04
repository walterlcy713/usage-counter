---
id: 013
title: Where does the Claude hook live, and how do Connect and Disconnect handle drift?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: [002]
---

## Question

"How does Claude Code on Windows run statusLine, and can a hook chain an existing one?" showed the hook must live outside Velopack's replaceable `current\` folder. It must also be referenced as `~/AppData/Local/QuotaBot/<dir>/QuotaBot.Hook.exe --chain <base64url>`. Decide:
- Where the hook binary lives, and how it is updated when QuotaBot updates while Claude sessions hold it open.
- What Connect does when there was no prior status line, given that this visibly hides footer hints. Warn? Print a minimal default line?
- How Connect locates the Claude config dir: auto-detect `CLAUDE_CONFIG_DIR`, or let the user pick.
- What Disconnect and uninstall do when the user has since edited or replaced the command (drift).
- Whether project or local `statusLine` overrides that suppress Usage should be surfaced to the user.

Blocked on the Desktop finding, because if Desktop runs statusLine too, the same hook covers it.

## Out of scope

Closed unresolved: "Does v1 need the statusLine hook at all?" removed the hook from v1. Reopen as part of a v2 effort if the hook returns.
