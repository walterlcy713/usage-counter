# QuotaBot

QuotaBot is a small always-on-top Windows widget that shows your **Claude Code**,
**Codex**, and **Antigravity** (**Gemini** and **Claude**) plan Usage — how much of each 5-hour Window and weekly Window you
have used, and when each Window will Reset. It renders as a compact concentric dual-ring strip (outer ring = 5h, inner ring = weekly) with a hover detail bar, is controlled entirely from the system tray, and speaks English and 繁體中文.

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

By default QuotaBot **only reads Claude Code's own cached Usage** from `.claude.json`, with no network traffic and no processes started. That cache refreshes whenever Claude Code checks usage itself, for example when you run `/usage`. If you mostly use Claude Desktop or VS Code, it may not refresh at all, so QuotaBot shows how old the numbers are and reminds you how to get fresh ones.

For live numbers, turn on **Claude usage polling** in the tray. It's off by default and asks for confirmation first:

1. When the cache is older than 15 minutes, QuotaBot checks that your Claude Code CLI is signed in. It uses `claude auth status`, which is local. If you're signed out, the Card asks you to run `/login`, and QuotaBot notices the sign-in within seconds.
2. It then runs `claude -p "/usage"`, which asks Anthropic through Claude Code's own sign-in and network settings. QuotaBot only reads the result.
3. **Known risk:** a Claude Code bug (#95822) can occasionally sign the CLI out during this check. If that happens, QuotaBot turns polling off and tells you; run `claude` and `/login` to sign in again. Claude Desktop and VS Code sign-ins are separate and not affected.

### Antigravity (Gemini & Claude)

QuotaBot automatically runs Antigravity's built-in `agy usage --json` subcommand
at startup, every 15 minutes, and shortly after local Antigravity conversation
files (`~/.gemini/antigravity/brain`, `~/.gemini/antigravity-cli/brain`) change
(with a 60-second cooldown). This runs with 0 model turns and separates the two
independent quota pools into **AGY Gemini** (`Antigravity Gemini`) and
**AGY Claude** (`Antigravity Claude`).

### Requirements

- **Claude numbers:** Claude Code CLI installed and logged in with a Pro or Max
  plan.
- **Codex numbers:** the Codex CLI or app used on this machine.
- **Antigravity numbers:** Antigravity CLI (`agy`) installed and signed in.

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
| Providers | Show or hide Claude Code, Codex, Antigravity Gemini, and Antigravity Claude |
| Claude usage polling | Off by default. Turning it on (after a confirmation) lets QuotaBot run `claude -p "/usage"` when the cache is stale |
| Always on top | Keep the widget above other windows |
| Click-through | Clicks pass through the widget; hold **Ctrl** to interact |
| Opacity | Widget transparency |
| Theme | System / Dark / Light (System follows the Windows app mode) |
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

```powershell
dotnet build QuotaBot.slnx -c Release
dotnet test QuotaBot.slnx -c Release
```

## Releasing

Tag `vX.Y.Z` and push the tag; CI publishes the installer to GitHub Releases.
See [docs/releasing.md](docs/releasing.md), including local packaging with
`build/pack.ps1`.

## Project docs

- [docs/spec.md](docs/spec.md) — product spec
- [docs/settings.md](docs/settings.md) — settings reference
- [docs/releasing.md](docs/releasing.md) — cutting a release
- [CONTEXT.md](CONTEXT.md) — domain vocabulary
- [docs/wayfinder/map.md](docs/wayfinder/map.md) — the wayfinding map of design decisions

## License

MIT — see [LICENSE](LICENSE).
