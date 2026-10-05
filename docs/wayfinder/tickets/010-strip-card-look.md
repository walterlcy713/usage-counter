---
id: 010
title: What should Strip and Card look like?
labels: [wayfinder:prototype]
parent: map
status: closed
assignee: Walter
blocked_by: []
---

## Question

Prototype the Strip and Card Views (static mock or quick WPF/HTML stub) covering: one vs two Providers, low / mid / high Usage colouring, time-to-Reset formatting, Snapshot age, a Window past its Reset, light/dark desktop backgrounds and opacity levels. The decision is the layout, sizing and colour rules the build will follow.

## Resolution

Walter chose **Variant B, Rings**, 2026-10-05. The prototype has all three variants and every scenario. It is on branch `prototype/strip-card`, file `prototypes/strip-card.prototype.html`.

**Strip**
- One compact pill per Provider, laid out horizontally:
  - a small Usage ring (about 22 px, 4 px stroke);
  - the Usage % in bold, then the Provider name in muted text;
  - time to Reset underneath, e.g. `3h40m`.
- When the shown Window isn't 5-hour, its length comes first, e.g. `7d · 5d2h`.
- After a Reset it shows `reset`.

**Card**
- One block per Provider.
- The header has the name (plus ⏳ for a Codex Snapshot older than 60 minutes) on the left and "updated x ago" on the right.
- Below the header, one ring per Window (about 52 px, 6 px stroke) with the % inside. Under each ring:
  - its label (`5h`, `Week`, `Week · Sonnet`);
  - time to Reset (`3h 40m`, `2d 14h`, or `reset`).

**Shared rules**
- Ring and number colours by Usage: below 50% green, 50–80% amber, 80% and above red.
- A Window past its Reset renders 0% with `reset`.
- Widget background is a translucent panel (blurred) in dark or light theme, with tray opacity 100/85/70/50.
- Strings are short enough for 繁中 too.
