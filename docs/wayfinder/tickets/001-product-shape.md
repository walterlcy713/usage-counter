---
id: 001
title: What is QuotaBot's product shape?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: []
---

## Question

What is QuotaBot, who is it for, what does it show, where does its data come from, and how is it presented and shipped? (The charting grill, 2026-10-04.)

## Resolution

Settled in the charting grill session. Vocabulary is in [`CONTEXT.md`](../../../CONTEXT.md).

**Audience & shipping**
- Distributable to other people: install, then it works against whichever Providers are Connected. No proxy considerations.
- Windows only, C# WPF on .NET 10. Data-reading code stays UI-agnostic so a future Mac/Linux UI is possible.
- Velopack installer + auto-update from GitHub Releases. Unsigned in v1 (README explains SmartScreen). Public repo, MIT.
- No telemetry or crash reporting. Logs only to `%LOCALAPPDATA%`. The only network traffic is the update check.
- UI in English + Traditional Chinese, following the Windows language with a tray override. Strings externalised from day one.

**Usage data**
- Usage means plan-quota percentage per Window plus time to Reset. Token counts and cost are not shown.
- Sources are local and official only. There are no unofficial APIs and no "Refresh now".
  - **Codex** is read from rollout `token_count` → `rate_limits` under `~/.codex/sessions`.
  - **Claude Code** is read from the `rate_limits` field the statusLine receives (v2.1.80+). A hook writes a Snapshot to `%LOCALAPPDATA%`.
- Connecting:
  - Codex is Connected automatically when its data folder exists.
  - Claude Code is Connected only when the user picks **Connect Claude Code…** in the tray. That backs up `settings.json` and chains the user's existing statusLine command. **Disconnect** restores it.
- Honour `CLAUDE_CONFIG_DIR` and `CODEX_HOME`. One account per Provider.
- Snapshots are never greyed out by age. Card shows "updated x ago". A Window past its Reset shows 0%.

**Presentation**
- Three Views, switched from the tray: Strip, Card (default) and Robot.
  - **Strip**: one line per Provider, showing 5h Usage and time to Reset.
  - **Card**: every Window, showing Usage, time to Reset and Snapshot age.
  - **Robot**: numbers appear only in a Bubble.
- **Robot**
  - Pixel art, 64×64 source frames, displayed at 1×/2×/3× (default 2×).
  - Mood comes from the highest 5-hour-Window Usage: chill below 50%, sweat from 50% to 80%, panic at 80% and above. These thresholds are fixed. It sleeps when there is no data.
  - Animations, as horizontal PNG strips at 8 fps:

    | Animation | Frames | Playback |
    |---|---|---|
    | `idle_chill` | 6 | loop |
    | `idle_sweat` | 6 | loop |
    | `idle_panic` | 6 | loop |
    | `sleep` | 4 | loop |
    | `hover` | 4 | plays once, then holds its last frame |
    | `click` | 8 | plays once |
    | `talk` | 4 | loop |
    | `celebrate` | 8 | plays once |
    | `alert` | 6 | plays once |

  - The Robot stays put (no walking).
  - Bubbles appear on hover, on events (every +10%, Alert, Reset, newly Connected) and as idle chatter every 15 minutes by default (configurable).
- **Alerts**: a toast plus the Robot `alert` animation when Usage crosses the threshold (default 90%, configurable). The Reset toast is off by default.
- **Click-through**: when on, the user holds Ctrl to hover, click or drag.
- **Tray menu**:
  - Show/Hide
  - View
  - Providers (show/hide each)
  - Connect/Disconnect Claude Code
  - Always on top
  - Click-through
  - Opacity (100/85/70/50)
  - Robot (size, Bubble interval)
  - Alerts (threshold, Reset toast)
  - Language
  - Start with Windows (default on)
  - Check for updates
  - Exit
- **Art**: Claude produces placeholder pixel art plus an AI-generation brief. Walter later replaces the art with AI-generated sprites.
