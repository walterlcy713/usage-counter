---
id: 011
title: Should old Snapshots be marked Stale after all?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: [004]
---

## Question

"What is QuotaBot's product shape?" decided never to grey out Snapshots by age. That rested on the claim that the 5-hour Window is fixed from the first message, so Usage cannot change while the user is idle. "What are the semantics of Claude Code's statusLine rate_limits?" found Anthropic calls `five_hour` *rolling* and nothing official confirms the first-message anchor. If a Window rolls, an idle Snapshot overstates Usage as old usage ages out. Usage from other surfaces (claude.ai, Desktop) also goes unseen until the next Claude Code response. Given the Codex findings too, keep the decision, or introduce a Stale threshold or indicator? If so, what threshold, and how does it look in each View and the Robot's Mood?

## Context

- Evidence from "Does the Desktop Code tab run the user's statusLine?": a fresh CLI request at 00:21 got `five_hour.resets_at` 05:20. That suggests the 5-hour Window is anchored to the first request and fixed, like Codex. It is a single sample.
- Desktop usage never reaches the hook, so a Desktop-heavy user's Claude Snapshot can lag for hours.

## Resolution

Walter, 2026-10-05. Snapshots are still never greyed out by age.

**Why the original decision holds**
- Both Providers' Windows are fixed. Codex is confirmed; Claude is very likely.
- Claude is now polled every 15 minutes.

**The remaining blind spot**
- Codex use on other surfaces (cloud, web, other machines) only appears at the next local Codex request.
- Card shows each Snapshot's age.
- A Codex row older than 60 minutes gets a small ⏳ marker. Hovering it explains that use on other devices may not be counted yet.

**Display rule**
- Concurrent Codex sessions can dip by 1 point. Within the same Window, show the recent maximum.
