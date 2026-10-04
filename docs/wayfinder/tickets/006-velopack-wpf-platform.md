---
id: 006
title: Can a Velopack-installed WPF app do toasts, start-with-Windows and auto-update?
labels: [wayfinder:research]
parent: map
status: closed
assignee: Claude (research agent)
blocked_by: []
---

## Question

For an unpackaged .NET 10 WPF app installed per-user via Velopack and updated from GitHub Releases: how are Windows toast notifications sent (AUMID / shortcut requirements, Microsoft.Toolkit vs Windows App SDK, does Velopack's shortcut carry an AUMID)? How is "Start with Windows" best implemented (Run key vs Startup shortcut) so it survives Velopack updates (versioned folders)? How does Velopack's GitHub Releases update source work for a public repo, including uninstall hooks (needed to Disconnect Claude Code on uninstall)? Any SmartScreen / Defender issues for unsigned Velopack installers? Also: tray icon (`NotifyIcon`) options in WPF without WinForms, and click-through (`WS_EX_TRANSPARENT`) toggled while Ctrl is held.

## Context

Findings: `docs/research/velopack-wpf-platform.md` on branch `research/velopack-wpf-platform`.

## Resolution

Full findings are in `docs/research/velopack-wpf-platform.md` on branch `research/velopack-wpf-platform`.

**Install path**
- Velopack installs to `%LocalAppData%\QuotaBot\current\QuotaBot.exe` and updates it in place, so the path never changes.
- Startup shortcuts, toast identity, tray identity and the Claude statusLine hook can all point at that path.

**Toasts**
- Velopack sets the AUMID `velopack.QuotaBot` on both the shortcut and the process. QuotaBot must not override it.
- Try plain WinRT toasts first.
- Fall back to the Windows App SDK `AppNotificationManager` (self-contained).
- Don't use the Community Toolkit notifications package: it is archived.

**Start with Windows**
- Pack with `--shortcuts StartMenuRoot,Startup`. Updates keep the Startup shortcut, and an opt-out survives updates.
- The tray toggle deletes or recreates the shortcut.

**Updates and uninstall**
- Updates come from the GitHub Releases source. Each check is one API call (60/h unauthenticated limit). Releases must be published, not drafts.
- Run Disconnect in `OnBeforeUninstallFastCallback`. It runs headless, after the app is killed, and must finish within 30 s.

**Unsigned installer**
- Users get the "Windows protected your PC" warning, and reputation resets on every release.
- **Windows 11 Smart App Control blocks unsigned apps outright, with no override.**
- The upgrade path is Azure Artifact Signing (US$9.99/month).

**Tray**
- Use H.NotifyIcon.Wpf 2.4.1 (MIT).

**Click-through**
- Toggle `WS_EX_TRANSPARENT` by polling Ctrl every 30–50 ms. Don't use a global keyboard hook.
- Per-monitor DPI manifest. Nearest-neighbour scaling for sprites.
- Ctrl doesn't work over elevated windows.

**Open, needs a spike**
- Toasts without the Start-menu shortcut.
- How large the Windows App SDK bundle is.
- How Task Manager's startup-disable interacts with the tray toggle.
- Rendering cost of the transparent window on low-end and mixed-DPI setups.
