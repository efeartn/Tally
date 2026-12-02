<div align="center">
  <img src="assets/tally-128.png" alt="Tally Logo" width="96" height="96" />
  <h1>Tally</h1>
  <p>Fast, minimalist, pure-local <strong>Steam Achievement Manager</strong> &amp; <strong>Multi-Game Idler</strong> for Windows.</p>

  <p>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPLv3-6366F1.svg?style=flat-square" alt="License: GPL v3" /></a>
    <a href="https://github.com/efeartn/Tally/actions/workflows/ci.yml"><img src="https://github.com/efeartn/Tally/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
    <a href="https://github.com/efeartn/Tally/releases/latest"><img src="https://img.shields.io/github/v/release/efeartn/Tally?style=flat-square&color=10B981" alt="Latest Release" /></a>
    <img src="https://img.shields.io/badge/Platform-Windows%20x64-0EA5E9.svg?style=flat-square" alt="Platform: Windows x64" />
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4.svg?style=flat-square" alt=".NET 8.0" />
  </p>
</div>

---

## Download

Grab the latest release from [**GitHub Releases**](https://github.com/efeartn/Tally/releases/latest) in either distribution mode:

| Package | File | Best For |
| --- | --- | --- |
| **Setup Installer** | `Tally-Setup-win-x64.exe` | Standard Windows install with Start Menu shortcut, optional Desktop icon, clean uninstaller, and seamless in-app Setup updates. |
| **Portable Single-File** | `Tally-Portable-win-x64.exe` | Zero-install single `.exe` you can drop anywhere (USB or folder) with atomic self-updating. |

Every release also publishes `SHA256SUMS.txt`, which Tally's built-in updater verifies automatically before applying any update.

---

## Overview

**Tally** is a free, open-source (**GNU GPLv3**) Windows desktop application built with **.NET 8**, **WPF**, and **MVVM** (`CommunityToolkit.Mvvm`). Inspired by the speed and directness of classic Steam Achievement Manager—upgraded with a clean dark UI, real Steam game names, low CPU/RAM usage, built-in auto-updates, and an isolated multi-game idler—Tally runs strictly locally without Steam credentials, browser cookies, or API keys.

### Core Features

- **Pure Local & Zero-Login**
  - Auto-locates your local Steam installation via Windows Registry (`HKCU\Software\Valve\Steam`) and dynamically loads Steam's own `steamclient64.dll` / `steamclient.dll` at runtime.
  - Never asks for Steam passwords, 2FA codes, cookies, or Web API keys.
  - Zero Valve binaries are bundled or committed in this repository.
- **Official Steam Library & Real Game Names**
  - Discovers installed and owned games from `libraryfolders.vdf`, `appmanifest_*.acf`, `localconfig.vdf`, `appcache/librarycache`, and `UserGameStatsSchema_*.bin`.
  - Resolves official Steam titles, app types (filtering out DLC/Tool clutter by default), and modern artwork paths directly via a transient local `ISteamApps001/008` metadata query cached under `%LocalAppData%\Tally\cache\app_metadata.json`.
  - Reads Steam's local cover art in-place with zero disk duplication, falling back to hashed Steam CDN artwork only when needed.
- **Lightweight, Modernized UI (Low CPU & RAM)**
  - Clean 48px top tab bar (`Games` | `Achievements` | `Idler`) with full-width virtualized **Cover Grid** and compact **List** view toggle plus `Ctrl+K` quick switcher.
  - Bounded LRU decoded image cache (`DecodePixelWidth`-constrained), zero-allocation Win32 `CreateToolhelp32Snapshot` process guard, off-UI-thread polling, zero active timers when not idling, and automatic worker release when leaving Achievements.
- **Achievement & Stats Manager**
  - Search, `All` / `Locked` / `Unlocked` / `Hidden` filters, **Reveal Hidden** toggle, inline unlock progress bar, **Unlock All**, **Lock All**, and **Reset Stats**.
  - Explicit dirty-state staging: review pending edits and commit cleanly to Steam (`StoreStats`) with **Commit Changes** or revert with **Discard**.
  - Dedicated **Stats** tab for viewing and editing integer and float stats with range and increment-only validation.
- **Pure Local Multi-Game Idler**
  - Idle up to **32 games simultaneously** via isolated child workers bound to a Windows Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`).
  - Live elapsed timers, per-game and default **Auto-Stop Timers**, **Stop All**, and **Minimize to System Tray**.
- **Built-In Auto-Updater**
  - Checks GitHub Releases automatically on startup (configurable) and prompts before updating, showing release notes, live download progress, and strict **SHA-256** verification against `SHA256SUMS.txt`.
  - Automatically downloads and applies the matching **Setup Installer** or **Portable** binary.
- **Safety Guardrails**
  - Real-time Steam client status monitor and running-game / VAC-protected process guard that warns and blocks commits while any game is running.

---

## Architecture

```text
Tally.exe (WPF UI / Parent Host)
 ├── Tally.Core (Platform-agnostic models, VDF parsers, library/metadata cache, updater, idler logic)
 └── Platform/Windows/ (Isolated behind Tally.Core/Abstractions/ interfaces)
      ├── WindowsJobObject (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE)
      ├── WindowsWorkerSupervisor (JSON-RPC over UTF-8 stdin/stdout)
      ├── WindowsSteamMetadataResolver (Transient --resolve-apps worker, appId = 0)
      ├── WindowsGameProcessGuard (Zero-alloc CreateToolhelp32Snapshot VAC & game guard)
      ├── WindowsSteamLocator (Registry discovery)
      ├── WindowsUpdateApplier (Setup installer launcher / atomic Portable swapper)
      └── WindowsTrayService (System Tray status & quick actions)
            │
            ├──▶ Tally.exe --worker <AppID_1> ──▶ steamclient64.dll (SteamAppId = AppID_1)
            └──▶ Tally.exe --worker <AppID_N> ──▶ steamclient64.dll (SteamAppId = AppID_N)
```

- **Crash-Proof Process Isolation:** Each game runs in a lightweight `--worker <AppID>` child process attached to a **Windows Job Object** with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`. If Tally crashes or is force-closed, Windows immediately terminates all worker processes so Steam never retains ghost "In-Game" statuses.
- **Future Cross-Platform Ready:** All Win32 Registry, P/Invoke vtables, Job Objects, updater launch, and Tray code live under `src/Tally.App/Platform/Windows/`, keeping `Tally.Core` strictly cross-platform.

---

## Building from Source

### Prerequisites

- **Windows 10 / 11 (x64)**
- **.NET 8 SDK** (`8.0.x`)
- **Inno Setup 6** (optional, only required to build `Tally-Setup-win-x64.exe`)
- **Steam Desktop Client** installed locally (only required at runtime; unit tests run headlessly without Steam)

### Build, Test & Publish

```powershell
# Restore & build Release
dotnet restore Tally.sln
dotnet build Tally.sln -c Release --no-restore

# Run unit & Windows Job Object integration tests
dotnet test Tally.sln -c Release --no-build --verbosity normal

# Publish Portable single-file executable (win-x64)
dotnet publish src/Tally.App/Tally.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=none -p:DebugSymbols=false -o dist

# Publish Setup payload & compile Inno Setup installer
dotnet publish src/Tally.App/Tally.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false `
  -o dist/setup-payload
"setup" | Set-Content -NoNewline dist/setup-payload/.installed
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\Tally.iss
```

---

## Non-Affiliation & VAC Safety Disclaimer

- **Non-Affiliation:** Tally is an independent, community-maintained open-source project and is **not affiliated with, endorsed by, or connected to Valve Corporation or Steam**. Steam and Valve are trademarks of Valve Corporation.
- **VAC & Anti-Cheat Safety:** Never modify achievements or statistics while a Steam game—especially a **VAC-protected** or third-party anti-cheat game—is actively running. Tally includes a live running-game detector that blocks commits when game processes are detected, and operates solely through official local Steam client interfaces while no game is running. You remain solely responsible for how you use this tool with your Steam account.

---

## License

Tally is free software licensed under the **GNU General Public License v3.0 or later (`GPL-3.0-or-later`)**. See [LICENSE](LICENSE) for the full license text.
