# DRAFT — QuotaBot settings

Draft for "What is in the settings file?" (`docs/wayfinder/tickets/018-settings.md`).

## Location and lifetime

- The settings file is `%LOCALAPPDATA%\QuotaBot\settings.json`. Logs live in `%LOCALAPPDATA%\QuotaBot\logs\`.
- Both are **outside** Velopack's `current\` folder, so they survive updates. Velopack's uninstall deletes the whole `%LOCALAPPDATA%\QuotaBot` folder, so uninstalling also removes settings and logs.
- Writes are atomic: write to `settings.json.tmp`, then rename. On a parse error, QuotaBot keeps the broken file as `settings.json.bad`, logs it and starts with defaults.
- "Start with Windows" is **not** stored in the file. The Startup shortcut's existence is the state, so it can't drift if the user disables it in Task Manager or deletes the shortcut.

## Schema (v1), with defaults

```jsonc
{
  "schemaVersion": 1,
  "view": "card",                    // card | strip | robot
  "placement": {                     // see "Position" below
    "monitor": null,                 // device name of the monitor; null = primary
    "anchor": "topRight",            // topLeft | topRight | bottomLeft | bottomRight
    "offsetX": 24, "offsetY": 24     // distance from the anchor corner of the work area, in DIPs
  },
  "alwaysOnTop": true,
  "clickThrough": false,             // when true, hold Ctrl to interact
  "opacity": 85,                     // 100 | 85 | 70 | 50
  "theme": "system",                 // system | dark | light  (system follows Windows app mode)
  "language": "system",              // system | en | zh-Hant
  "providers": {
    "claudeCode": { "visible": true, "polling": true },
    "codex":      { "visible": true }
  },
  "robot": {
    "scale": 1,                      // 1 | 2
    "bubbleIntervalMinutes": 15      // 15 | 30 | 60 | 0 (= off)
  },
  "alerts": {
    "thresholdPercent": 90,          // 70 | 80 | 90 | 95
    "toast": true,
    "resetToast": false
  },
  "updates": { "autoCheck": true },

  // ---- file-only (advanced; no tray item) ----
  "advanced": {
    "claudePollMinutes": 15,         // minimum 5
    "claudeConfigDir": null,         // overrides CLAUDE_CONFIG_DIR detection
    "codexHome": null,               // overrides CODEX_HOME detection
    "logLevel": "info"               // info | debug
  }
}
```

## Tray versus file

| Setting | Tray | File |
|---|---|---|
| View, providers visible, Claude polling on/off | ✓ | ✓ |
| Always on top, click-through, opacity, theme, language | ✓ | ✓ |
| Robot size, Bubble interval | ✓ | ✓ |
| Alert threshold, toast, Reset toast | ✓ | ✓ |
| Start with Windows | ✓ | — (the shortcut is the state) |
| Check for updates (action) and auto-check | ✓ | ✓ |
| Claude poll interval, config-dir overrides, log level | — | ✓ |

Edits made in the file apply when QuotaBot next starts, or immediately if QuotaBot watches the file (draft: it does).

## Position

- Views have different sizes: Strip is small, Card is taller, and the Robot is 96 or 192 px. So the window is stored as an **anchor corner plus offset**, not as x/y.
  - When a View changes, the window grows away from the nearest screen corner and never off-screen.
  - The anchor is whichever corner of the work area is nearest when the user finishes dragging.
- **Monitor changes**: if the saved monitor is gone (laptop undocked), QuotaBot uses the same anchor on the primary monitor. It then clamps the window inside the work area.
- **DPI**: offsets are stored in DIPs. The Robot is drawn at whole multiples of the monitor's real pixels, so it stays crisp at 125% and 150% scaling.

## Migration

- `schemaVersion` increases on breaking changes.
- On load, QuotaBot migrates step by step (v1 → v2 → …), backs up the old file as `settings.v1.json` and writes the new one.
- Unknown keys are kept, so a downgrade doesn't wipe newer settings.

## Open questions (in the chat)

1. Theme default `system` (follow Windows app mode)? This hasn't been decided yet.
2. Anchor-corner placement instead of raw x/y?
3. Should the Claude poll interval stay file-only (minimum 5 min), or appear in the tray?
