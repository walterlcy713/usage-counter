# QuotaBot

QuotaBot is a small always-on-top Windows widget that shows your **Claude Code**
and **Codex** plan Usage — how much of each 5-hour Window and weekly Window you
have used, and when each Window will Reset. It has three Views (**Strip**, one
line per Provider; **Card**, every Window in detail; **Robot**, an animated
character whose Mood reflects Usage), is controlled
entirely from the system tray, and speaks English and 繁體中文.

## Status

**v1 complete** — Strip, Card and Robot Views, Alerts, auto-update. Releases
start once the GitHub repository is published.

## How it gets your usage

QuotaBot never calls a usage API itself and never reads or stores your tokens,
cookies or credentials.

### Codex

QuotaBot reads your local Codex session files:

- `%USERPROFILE%\.codex\sessions` and `%USERPROFILE%\.codex\archived_sessions`
- or the same folders under `CODEX_HOME`, if you set it

This involves **no network traffic** — the numbers come from what the Codex CLI
or app already wrote to disk.

### Claude Code

Controlled by **Claude usage polling** (on by default; turn it off in the tray):

1. QuotaBot reads Claude Code's own cached Usage from `.claude.json`.
2. When that cache is older than 15 minutes, QuotaBot runs your installed
   `claude` CLI with `/usage` (`claude -p "/usage"`). That command asks Anthropic
   using Claude Code's own login — QuotaBot only reads the printed result.

With Claude usage polling off, QuotaBot doesn't show Claude Code.

### Requirements

- **Claude numbers:** Claude Code CLI installed and logged in with a Pro or Max
  plan.
- **Codex numbers:** the Codex CLI or app used on this machine.

## Privacy

- No telemetry, no crash reporting.
- The only network traffic QuotaBot itself makes is the update check against
  GitHub Releases.
- Logs stay on your machine in `%LOCALAPPDATA%\QuotaBot\logs`.

## Install

1. Download `QuotaBot-win-Setup.exe` from GitHub Releases.
2. Run it. It installs per-user — no admin rights needed.
3. QuotaBot starts with Windows by default (toggle it in the tray).

Updates install automatically: QuotaBot downloads them in the background and
applies them on the next restart, or right away from the tray's
**Restart to update**.

### Unsigned build notice

Builds are not code-signed yet.

- **SmartScreen** may show "Windows protected your PC". Click **More info**,
  then **Run anyway**.
- **Smart App Control** (Windows 11) blocks unsigned apps and has no per-app
  override. If it is on, QuotaBot cannot run until builds are signed.

## Using it

Right-click the tray icon for the menu:

| Item | What it does |
| --- | --- |
| View | Switch between Strip, Card and Robot |
| Providers | Show or hide Claude Code and Codex |
| Claude usage polling | Allow running `claude -p "/usage"` when the cache is stale |
| Always on top | Keep the widget above other windows |
| Click-through | Clicks pass through the widget; hold **Ctrl** to interact |
| Opacity | Widget transparency |
| Theme | System / Dark / Light (System follows the Windows app mode) |
| Robot | Robot View options |
| Alerts | Alert when a Window's Usage crosses a threshold |
| Language | English / 繁體中文 |
| Start with Windows | Launch at sign-in |
| Check for updates | Check GitHub Releases now (shows "Updates not configured" in builds without a repo URL) |
| Restart to update | Appears when an update is ready; restarts into it |
| Exit | Quit QuotaBot |

Settings are stored in `%LOCALAPPDATA%\QuotaBot\settings.json`. See
[docs/settings.md](docs/settings.md) for every key.

## Build from source

Requirements:

- .NET 10 SDK
- Node 24 (only needed to regenerate Robot sprites)

```powershell
dotnet build QuotaBot.slnx -c Release
dotnet test QuotaBot.slnx -c Release
node tools/robot-export/export.mjs   # regenerate Robot sprites
```

## Releasing

Tag `vX.Y.Z` and push the tag; CI publishes the installer to GitHub Releases.
See [docs/releasing.md](docs/releasing.md), including local packaging with
`build/pack.ps1`.

## Project docs

- [docs/spec.md](docs/spec.md) — product spec
- [docs/settings.md](docs/settings.md) — settings reference
- [docs/releasing.md](docs/releasing.md) — cutting a release
- [docs/bubble-copy.md](docs/bubble-copy.md) — Robot speech-bubble copy
- [docs/robot-art-brief.md](docs/robot-art-brief.md) — Robot art brief
- [CONTEXT.md](CONTEXT.md) — domain vocabulary
- [docs/wayfinder/map.md](docs/wayfinder/map.md) — the wayfinding map of design decisions

## License

MIT — see [LICENSE](LICENSE).
