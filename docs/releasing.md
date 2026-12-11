# Releasing UsageCounter

UsageCounter ships as a per-user Velopack installer, published to GitHub Releases.
The installed app updates itself from the same Releases (see
[spec §5](spec.md#5-install-update-and-release)).

## One-time setup

1. Create the GitHub repository. It must be **public**: the updater reads
   Releases without a token.
2. Push `master`. CI (`.github/workflows/ci.yml`) builds and tests every push to master and every
   pull request.

## Cutting a release

```powershell
git tag v0.2.0
git push origin v0.2.0
```

The tag triggers `.github/workflows/release.yml`, which:

1. Builds and tests the solution, like CI.
2. Downloads the previous release (so Velopack can build a delta package;
   this step is allowed to fail on the very first release).
3. Runs `build/pack.ps1` with the tag's version and the repository URL.
4. Uploads `UsageCounter-win-Setup.exe`, the packages and the release feed with
   `vpk upload github --publish`.

The release is **published**, never left as a draft — draft releases are
invisible to the updater.

Tags must be `v` + SemVer (`v1.2.3`); the leading `v` is stripped to get the
version.

## How the update URL is stamped

`build/pack.ps1 -RepoUrl <url>` passes `-p:UsageCounterRepoUrl=<url>` to
`dotnet publish`, which bakes the GitHub Releases source into the app. The
release workflow passes this repository's URL. Local builds leave it empty, and
the app shows "Updates not configured" instead of checking for updates.

## Packaging locally

```powershell
powershell -ExecutionPolicy Bypass -File build/pack.ps1 -Version 0.1.0
```

- Output: `publish/` (self-contained win-x64 app) and `releases/`
  (`UsageCounter-win-Setup.exe`, `UsageCounter-<version>-full.nupkg`,
  `UsageCounter-win-Portable.zip`, `releases.win.json`, `RELEASES`,
  `assets.win.json`). Both folders are gitignored.
- `-Configuration` defaults to `Release`.
- `vpk` is pinned in `.config/dotnet-tools.json`; `dotnet tool restore`
  installs it.

## Post-release checklist (manual)

After each release, on a **clean Windows user account**:

- [ ] Download `UsageCounter-win-Setup.exe` from the release and install it (no admin prompt).
- [ ] Sign out and in: UsageCounter starts with Windows.
- [ ] Both Providers (Claude Code and Codex) show Usage.
- [ ] With the previous version installed, the new version downloads in the
      background and applies on restart (or via "Restart to update").
- [ ] Robot View: hovering shows the summary Bubble and holds the thumbs-up;
      clicking plays the jump; dragging moves the widget without triggering a
      click; Mood changes with 5-hour Window Usage.
- [ ] Alerts: crossing the threshold gives exactly one toast plus the alert
      animation; a Reset gives the celebrate animation, plus a toast only when
      the Reset toast is on.
- [ ] Click-through + Ctrl works over the Robot.
- [ ] Crisp at 1x and 2x on 100%, 125% and 150% displays, and on a mixed-DPI
      multi-monitor setup if available.
- [ ] Uninstall from Settings → Apps: `%LOCALAPPDATA%\UsageCounter` is removed.

## Signing

Builds are unsigned in v1 (SmartScreen warns; Smart App Control blocks). Signing
is a post-v1 topic — see
[docs/wayfinder/tickets/012-signing-revisited.md](wayfinder/tickets/012-signing-revisited.md).
