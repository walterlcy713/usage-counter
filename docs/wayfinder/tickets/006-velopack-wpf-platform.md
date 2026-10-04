---
id: 006
title: Can a Velopack-installed WPF app do toasts, start-with-Windows and auto-update?
labels: [wayfinder:research]
parent: map
status: open
assignee:
blocked_by: []
---

## Question

For an unpackaged .NET 10 WPF app installed per-user via Velopack and updated from GitHub Releases: how are Windows toast notifications sent (AUMID / shortcut requirements, Microsoft.Toolkit vs Windows App SDK, does Velopack's shortcut carry an AUMID)? How is "Start with Windows" best implemented (Run key vs Startup shortcut) so it survives Velopack updates (versioned folders)? How does Velopack's GitHub Releases update source work for a public repo, including uninstall hooks (needed to Disconnect Claude Code on uninstall)? Any SmartScreen / Defender issues for unsigned Velopack installers? Also: tray icon (`NotifyIcon`) options in WPF without WinForms, and click-through (`WS_EX_TRANSPARENT`) toggled while Ctrl is held.

## Context

Findings: `docs/research/velopack-wpf-platform.md` on branch `research/velopack-wpf-platform`.
