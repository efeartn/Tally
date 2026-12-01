<div align="center">
  <img src="assets/tally-128.png" alt="Tally Logo" width="96" height="96" />
  <h1>Tally</h1>
  <p>Minimalist, pure-local <strong>Steam Achievement Manager</strong> &amp; <strong>Multi-Game Idler</strong> for Windows.</p>

  <p>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPLv3-6366F1.svg?style=flat-square" alt="License: GPL v3" /></a>
    <a href="https://github.com/efeartn/Tally/actions/workflows/ci.yml"><img src="https://github.com/efeartn/Tally/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
    <img src="https://img.shields.io/badge/Platform-Windows%20x64-0EA5E9.svg?style=flat-square" alt="Platform: Windows x64" />
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4.svg?style=flat-square" alt=".NET 8.0" />
  </p>
</div>

---

## Overview

**Tally** is a free, open-source (**GNU GPLv3**) Windows desktop application built with **.NET 8**, **WPF**, and **MVVM** (`CommunityToolkit.Mvvm`). It combines a clean achievement & numeric stat manager with an isolated multi-game idler inside a single dark minimalist workspace—without Steam credentials, browser cookies, or API keys.

### Core Features

- **Pure Local & Zero-Login**
  - Reads your local Steam installation via Windows Registry (`HKCU\Software\Valve\Steam`) and dynamically loads Steam's own `steamclient64.dll` / `steamclient.dll` at runtime.
  - Never requests Steam passwords, 2FA codes, cookies, or Web API keys.
  - Zero Valve binaries are bundled or committed in this repository.
- **Local Library & Binary VDF Schema Engine**
  - Discovers installed and known games directly from `libraryfolders.vdf`, `appmanifest_*.acf`, and `localconfig.vdf`, plus manual AppID loading.
  - Custom unit-tested Binary VDF parser for `appcache/stats/UserGameStatsSchema_<AppID>.bin` (achievements, localized display titles/descriptions, hidden flags, icons, permissions, and numeric stats).
  - Caches header artwork and achievement icons locally under `%LocalAppData%\Tally\cache`.
- **Achievement Manager & Explicit Commit Flow**
  - Instant search, `All` / `Locked` / `Unlocked` / `Hidden` filter pills, and a **Reveal Hidden** toggle.
  - Bulk **Unlock All**, **Lock All**, and **Reset Stats** (with inline confirmation).
  - Pending edits stay staged locally with clear dirty-state highlighting until you click **Save / Commit Changes** (or **Discard**).
  - Secondary **Stats** tab for viewing and editing numeric integer and float game stats with range and increment-only validation.
- **Pure Local Multi-Game Idler**
  - Idle up to **32 games concurrently** (respecting Steam's native concurrency limit) via isolated worker processes.
  - Live elapsed timers, optional **Auto-Stop Timers**, **Stop All** quick control, and **Minimize to System Tray**.
- **Safety Guardrails & UX**
  - Real-time Steam client connectivity monitoring.
  - Running-game and VAC-protected process detector that warns and blocks stat commits while any game is running.
  - Dark Linear/Raycast-inspired interface with `Ctrl+K` quick game switcher.

---

## Architecture

```text
Tally.exe (WPF UI / Parent Host)
 ├── Tally.Core (Platform-agnostic models, VDF parsers, library scanner, session/idler logic)
 └── Platform/Windows/ (Isolated behind ISteamLocator, ISteamClientBridge, IWorkerSupervisor)
      ├── WindowsJobObject (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE)
      ├── WindowsWorkerSupervisor (JSON-RPC over UTF-8 stdin/stdout)
      ├── WindowsGameProcessGuard (VAC & Steam process detector)
      ├── WindowsSteamLocator (Registry discovery)
      └── WindowsTrayService (System Tray status & quick actions)
            │
            ├──▶ Tally.exe --worker <AppID_1> ──▶ steamclient64.dll (SteamAppId = AppID_1)
            └──▶ Tally.exe --worker <AppID_N> ──▶ steamclient64.dll (SteamAppId = AppID_N)
```

- **Crash-Proof Process Isolation:** Each game runs in a lightweight `--worker <AppID>` child process bound to a **Windows Job Object** with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`. If Tally crashes or is force-terminated, Windows immediately terminates all worker processes so Steam never retains ghost "In-Game" statuses.
- **Future Cross-Platform Ready:** All Win32 Registry lookups, P/Invoke vtables, Job Objects, and Tray code live under `src/Tally.App/Platform/Windows/` (with Steam discovery, IPC bridging, process supervision, and game-process guarding isolated behind `Tally.Core/Abstractions/` interfaces), keeping `Tally.Core` strictly cross-platform.

---

## Building from Source

### Prerequisites

- **Windows 10 / 11 (x64)**
- **.NET 8 SDK** (`8.0.x`)
- **Steam Desktop Client** installed locally (only required at runtime; unit tests run headlessly without Steam)

### Build, Test & Publish

```powershell
# Restore & build Release
dotnet restore Tally.sln
dotnet build Tally.sln -c Release --no-restore

# Run unit & Windows Job Object integration tests
dotnet test Tally.sln -c Release --no-build --verbosity normal

# Publish a portable self-contained single-file Tally.exe (win-x64)
dotnet publish src/Tally.App/Tally.App.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=none `
  -p:DebugSymbols=false `
  -o dist
```

---

## Non-Affiliation & VAC Safety Disclaimer

- **Non-Affiliation:** Tally is an independent, community-maintained open-source project and is **not affiliated with, endorsed by, or connected to Valve Corporation or Steam**. Steam and Valve are trademarks of Valve Corporation.
- **VAC & Anti-Cheat Safety:** Never modify achievements or statistics while a Steam game—especially a **VAC-protected** or third-party anti-cheat game—is actively running. Tally includes a live running-game detector that blocks commits when game processes are detected, and operates solely through official local Steam client interfaces while no game is running. You remain solely responsible for how you use this tool with your Steam account.

---

## License

Tally is free software licensed under the **GNU General Public License v3.0 or later (`GPL-3.0-or-later`)**. See [LICENSE](LICENSE) for the full license text.
