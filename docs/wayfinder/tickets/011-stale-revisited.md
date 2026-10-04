---
id: 011
title: Should old Snapshots be marked Stale after all?
labels: [wayfinder:grilling]
parent: map
status: open
assignee:
blocked_by: [004]
---

## Question

"What is QuotaBot's product shape?" decided never to grey out Snapshots by age. That rested on the claim that the 5-hour Window is fixed from the first message, so Usage cannot change while the user is idle. "What are the semantics of Claude Code's statusLine rate_limits?" found Anthropic calls `five_hour` *rolling* and nothing official confirms the first-message anchor. If a Window rolls, an idle Snapshot overstates Usage as old usage ages out. Usage from other surfaces (claude.ai, Desktop) also goes unseen until the next Claude Code response. Given the Codex findings too, keep the decision, or introduce a Stale threshold or indicator? If so, what threshold, and how does it look in each View and the Robot's Mood?
