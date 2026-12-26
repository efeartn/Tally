<div align="center">
  <img src="assets/tally-128.png" alt="" width="76" height="76" />
  <h1>Tally</h1>
  <p><strong>Steam achievement manager and multi-game idler for Windows, macOS, and Linux</strong></p>
  <p>Review edits, back up stats, and idle up to 32 games through your local Steam client.</p>
  <p>
    <a href="#download"><strong>Download</strong></a> ·
    <a href="https://efeartn.github.io/Tally/">Website</a> ·
    <a href="#first-run">First run</a> ·
    <a href="#troubleshooting">Troubleshooting</a> ·
    <a href="#building-from-source">Build</a> ·
    <a href="CHANGELOG.md">Changelog</a>
  </p>
  <p>
    <a href="https://github.com/efeartn/Tally/actions/workflows/ci.yml"><img src="https://github.com/efeartn/Tally/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
    <a href="https://github.com/efeartn/Tally/releases/latest"><img src="https://img.shields.io/github/v/release/efeartn/Tally?color=6366f1" alt="Latest release" /></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPLv3+-6366f1" alt="GPLv3 or later" /></a>
  </p>
  <a href="assets/screenshots/library.png"><img src="assets/screenshots/library.png" width="900" alt="Tally library showing game covers, favorites, playtime, and active idle timers" /></a>
</div>

## Download

Tally uses the Steam desktop client already installed on your computer. It needs no separate login, Steam Guard code, cookies, or Web API key. Each release includes the .NET runtime. **No Valve binaries are bundled.**

| System | Latest release | Which one to choose |
| --- | --- | --- |
| Windows x64 | [Setup](https://github.com/efeartn/Tally/releases/latest/download/Tally-Setup-win-x64.exe) · [Portable](https://github.com/efeartn/Tally/releases/latest/download/Tally-Portable-win-x64.exe) | Setup adds a Start Menu shortcut and uninstaller. Portable runs from a single file. |
| macOS | [Apple Silicon](https://github.com/efeartn/Tally/releases/latest/download/Tally-macOS-arm64.dmg) · [Intel](https://github.com/efeartn/Tally/releases/latest/download/Tally-macOS-x64.dmg) | Match the architecture of your Steam client. Drag Tally into Applications. |
| Linux x64 | [AppImage](https://github.com/efeartn/Tally/releases/latest/download/Tally-Linux-x64.AppImage) · [Archive](https://github.com/efeartn/Tally/releases/latest/download/Tally-Linux-x64.tar.gz) | Make the AppImage executable, or extract the archive and run `./Tally`. |
| Linux ARM64 | [Archive](https://github.com/efeartn/Tally/releases/latest/download/Tally-Linux-arm64.tar.gz) | Extract the archive and run `./Tally` with a compatible Steam client. |

[Release notes and all files](https://github.com/efeartn/Tally/releases/latest) · [SHA-256 checksums](https://github.com/efeartn/Tally/releases/latest/download/SHA256SUMS.txt)

<details>
<summary>Verify a download or troubleshoot a publisher warning</summary>

Windows builds lack a publisher certificate. The macOS app is ad hoc signed and isn’t notarized. If you see a warning, confirm the source and compare your file’s SHA-256 hash with the matching entry in the same release’s `SHA256SUMS.txt`. If they differ, don’t run the download.

Run the command for your system in the download folder. Substitute your package’s filename if needed.

```powershell
# Windows
Get-FileHash .\Tally-Setup-win-x64.exe -Algorithm SHA256
```

```sh
# macOS
shasum -a 256 Tally-macOS-arm64.dmg

# Linux
sha256sum Tally-Linux-x64.AppImage
```
</details>

## First run

1. Open the Steam desktop client and sign in there. Close any running games.
2. Open Tally. The **Library** reads local Steam files, then fills in names and artwork. Use **F5** to refresh or **Ctrl+K** to search by name or AppID.
3. Pick a game to open **Manager**. Choose **Export** to save a JSON backup before changing anything.
4. Review pending edits and choose **Discard** or **Commit Changes to Steam**. To start an idle session instead, open **Idler**, choose games and a stop time, then click **Start Selected**.

> [!WARNING]
> Saving changes affects your Steam account. **Drip Unlock** writes changes as it runs. **Reset Stats** takes effect immediately after confirmation and cannot be undone. A backup can only restore values Steam allows you to edit. Close games before making changes, especially games with anti-cheat protection. Tally blocks writes when it detects a running game, but it cannot guarantee account safety.

## Features

| View | What you can do |
| --- | --- |
| **Library** | Switch between covers and a compact list, sort by playtime (persisted), pin favorites, and hide apps locally. Right-click a game to copy its AppID, open its install folder, or open the Store page; middle-click to toggle idling. |
| **Manager** | Filter locked, unlocked, hidden, or pending achievements. Use **Select** (with **Invert**) for batch edits, revert single rows, copy titles/API IDs, review numeric stats, or **Import** a JSON backup into pending changes. |
| **Drip Unlock** | Choose selected, pending, filtered, or all locked achievements. Set a randomized delay, shuffle the queue, and pause or stop it as needed. |
| **Idler** | Save groups as presets, persist your default timer, extend active sessions by **+30m**, and stop all sessions from the tray. **Select All** fills available slots from the filtered list, up to 32 active games. |
| **Settings** | Choose an accent, change close and tray behavior, manage artwork caches, and toggle automatic updates. **Low-RAM & Lite Mode** reduces image sizes and cache limits and disables blur, shadows, and transitions. |

### Screenshots

| [Manager](assets/screenshots/achievements.png) | [Idler](assets/screenshots/idler.png) | [Settings](assets/screenshots/settings.png) |
| --- | --- | --- |
| [![Achievement selection and progress](assets/screenshots/achievements.png)](assets/screenshots/achievements.png) | [![Session timers and game picker](assets/screenshots/idler.png)](assets/screenshots/idler.png) | [![Appearance and memory options](assets/screenshots/settings.png)](assets/screenshots/settings.png) |

### Keyboard shortcuts

On macOS, you can use **⌘** in place of **Ctrl**.

| Shortcut | Action |
| --- | --- |
| `Ctrl+1` · `Ctrl+2` · `Ctrl+3` | Open Library, Manager, or Idler |
| `Ctrl+K` | Search by game name or AppID |
| `Enter` · `Ctrl+Enter` | Open the selected search result or toggle its idle session |
| `Ctrl+F` | Focus the current search box |
| `Ctrl+A` | Select visible editable achievements in Select Mode |
| `Ctrl+S` | Commit pending edits to Steam |
| `F5` · `Ctrl+R` | Refresh Steam status, library, and metadata |
| `Esc` | Dismiss an overlay or leave Select Mode |

## Local data and network access

Tally reads manifests, account-specific playtime, and cached game data from your local Steam installation. It uses the installed Steam client to resolve metadata and apply changes. **Tally collects no telemetry or analytics.**

- **Artwork** comes from Steam’s local library cache and Tally’s cache. Tally can request missing covers and icons from Steam’s public CDN using app IDs and artwork paths.
- **Updates** come from GitHub Releases. Turn off **Auto-Check GitHub Releases** in Settings to check manually. The updater verifies the downloaded package against the release’s SHA-256 checksums before opening or applying it.

**Settings → Open AppData Folder** opens the directory containing `settings.json`, `cache/app_metadata.json`, and downloaded artwork in `cache/headers` and `cache/icons`. Clearing the disk artwork cache preserves settings, metadata, and Steam’s own files.

| System | Data folder |
| --- | --- |
| Windows | `%LocalAppData%\Tally` |
| macOS | `~/Library/Application Support/Tally` |
| Linux | `$XDG_DATA_HOME/Tally` or `~/.local/share/Tally` |

## Troubleshooting

<details>
<summary>A game, title, or playtime is missing</summary>

Start Steam, check the active account, and press **F5**. Try the **All** and **Hidden** filters or enter the AppID directly. A dash in the hours column means Steam recorded a last-played date without caching playtime locally.
</details>

<details>
<summary>Tally cannot load Steam on macOS or Linux</summary>

On Apple Silicon, use the Intel build with Rosetta if your Steam client library is Intel-only. On Linux, Tally checks native, Flatpak, and Snap locations. For a custom installation on either platform, set `TALLY_STEAM_PATH` or `STEAM_DIR` to the installation folder and, if necessary, `TALLY_STEAMCLIENT_PATH` to the client library.

If the Linux AppImage won’t launch, run `chmod +x Tally-Linux-x64.AppImage` first. If FUSE is unavailable, try `./Tally-Linux-x64.AppImage --appimage-extract-and-run` or use the archive.
</details>

<details>
<summary>Saving is blocked or Drip Unlock is paused</summary>

Check the warning banner for a running game, close the game, and refresh. Confirm Steam is online and correct any invalid stat values. Server-protected values cannot be edited through Tally.
</details>

<details>
<summary>The window closed but games are still idling</summary>

By default, Tally stays in the tray while sessions are active. Open its tray menu and choose **Stop All Idlers** or exit Tally. You can change this behavior in Settings.
</details>

## Building from source

Install the **.NET 8 SDK**. The test suite uses synthetic fixtures and runs without Steam.

```sh
dotnet build Tally.sln -c Release
dotnet test Tally.sln -c Release
```

| Project | Responsibilities |
| --- | --- |
| [Tally.Core](src/Tally.Core) | Steam file parsing, library discovery, settings, backups, and session coordination |
| [Tally.App](src/Tally.App) | Avalonia UI, platform integration, process guard, and isolated Steam workers |
| [Tally.Tests](src/Tally.Tests) | Unit tests and headless Avalonia integration tests |

The UI uses a short-lived `--resolve-apps` helper for metadata and separate `--worker` processes for games. See the [contribution guide](CONTRIBUTING.md) for development notes and the [release workflow](.github/workflows/release.yml) for platform packaging.

[Report a bug](https://github.com/efeartn/Tally/issues) · [Report a security issue privately](SECURITY.md) · [Version history](CHANGELOG.md)

## License

Tally is independent of Valve and is distributed without warranty under the [GNU GPL v3.0 or later](LICENSE). Steam and Valve are trademarks of Valve Corporation.
