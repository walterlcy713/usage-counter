# UsageCounter settings

Settled in "What is in the settings file?" (`docs/wayfinder/tickets/018-settings.md`).

## Location and lifetime

- The settings file is `%LOCALAPPDATA%\UsageCounter\settings.json`. Logs live in `%LOCALAPPDATA%\UsageCounter\logs\`.
- Both are **outside** Velopack's `current\` folder, so they survive updates. Velopack's uninstall deletes the whole `%LOCALAPPDATA%\UsageCounter` folder, so uninstalling also removes settings and logs.
- Writes are atomic: write to `settings.json.tmp`, then rename. On a parse error, UsageCounter keeps the broken file as `settings.json.bad`, logs it and starts with defaults.
- "Start with Windows" is **not** stored in the file.
  - The state is the Startup shortcut `UsageCounter.lnk` existing **and** not being disabled by Task Manager. Task Manager records that in `HKCU\…\Explorer\StartupApproved\StartupFolder`, as a 12-byte value: an odd first byte (`03…`) means disabled, and `02…` means enabled.
  - So the tray can't drift from reality if the user disables UsageCounter in Task Manager or deletes the shortcut.
  - Turning it on from the tray recreates the shortcut and clears a Task Manager "disabled" marker.

## Schema (v2), with defaults

```jsonc
{
  "schemaVersion": 2,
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
    "claudeCode": {
      "visible": true,
      "polling": false,              // opt-in; only effective with pollingConsentAt set (consent dialog). A hand edit to true without consent is reset to false on load, with a WARN.
      "pollingConsentAt": null       // ISO time the user accepted the consent dialog; null = never/cleared
    },
    "codex":      { "visible": true },
    "antigravityGemini": { "visible": true },
    "antigravityClaude": { "visible": true }
  },
  "alerts": {
    "thresholdPercent": 90,          // 70 | 80 | 90 | 95
    "toast": true,
    "resetToast": false
  },
  "updates": { "autoCheck": true },
  "hints": {
    "pollingIntroShown": false       // one-time first-run tray balloon about where Claude numbers come from
  },

  // ---- file-only (advanced; no tray item) ----
  "advanced": {
    "claudePollMinutes": 15,         // minimum 5
    "claudeConfigDir": null,         // overrides CLAUDE_CONFIG_DIR detection
    "codexHome": null,               // overrides CODEX_HOME detection
    "antigravityPollMinutes": 15,    // minimum 5
    "antigravityCliPath": null,      // overrides agy.exe detection
    "antigravityHome": null,         // overrides ~/.gemini brain-watch root
    "logLevel": "info"               // info | debug
  }
}
```

## Tray versus file

| Setting | Tray | File |
|---|---|---|
| Providers visible, Claude polling on/off | ✓ | ✓ |
| Always on top, click-through, opacity, theme, language | ✓ | ✓ |
| Alert threshold, toast, Reset toast | ✓ | ✓ |
| Start with Windows | ✓ | — (the shortcut is the state) |
| Check for updates (action) and auto-check | ✓ | ✓ |
| Claude poll interval, config-dir overrides, log level | — | ✓ |

Edits made in the file apply when UsageCounter next starts, or immediately if UsageCounter watches the file (it does).

## Position

- Views have different sizes: Strip is small, Card is taller, and the Robot is 96 or 192 px. So the window is stored as an **anchor corner plus offset**, not as x/y.
  - When a View changes, the window grows away from the nearest screen corner and never off-screen.
  - The anchor is whichever corner of the work area is nearest when the user finishes dragging.
- **Monitor changes**: if the saved monitor is gone (laptop undocked), UsageCounter uses the same anchor on the primary monitor. It then clamps the window inside the work area.
- **DPI**: offsets are stored in DIPs. The Robot is drawn at whole multiples of the monitor's real pixels, so it stays crisp at 125% and 150% scaling.

## Migration

- **v1 → v2**:
  - Sets `providers.claudeCode.polling` to `false` and `pollingConsentAt` to `null`. v1 turned polling on without asking, so polling must be re-enabled through the consent dialog.
  - Adds the `hints` defaults.
  - The original file is backed up as `settings.v1.json`.


- `schemaVersion` increases on breaking changes.
- On load, UsageCounter migrates step by step (v1 → v2 → …), backs up the old file as `settings.v1.json` and writes the new one.
- Unknown keys are kept, so a downgrade doesn't wipe newer settings.

