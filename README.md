<div align="center">
  <img src="assets/tally-128.png" alt="Tally Logo" width="96" height="96" />
  <h1>Tally</h1>
  <p>Fast, minimalist, pure-local <strong>Steam Achievement Manager</strong> &amp; <strong>Multi-Game Idler</strong> for Windows.</p>

  <p>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPLv3-6366F1.svg?style=flat-square" alt="License: GPL v3" /></a>
    <a href="https://github.com/efeartn/Tally/actions/workflows/ci.yml"><img src="https://github.com/efeartn/Tally/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
    <a href="https://github.com/efeartn/Tally/releases/latest"><img src="https://img.shields.io/github/v/release/efeartn/Tally?style=flat-square&color=10B981" alt="Latest Release" /></a>
    <a href="https://github.com/efeartn/Tally/releases"><img src="https://img.shields.io/github/downloads/efeartn/Tally/total?style=flat-square&color=6366F1" alt="Downloads" /></a>
    <img src="https://img.shields.io/badge/Platform-Windows%20x64-0EA5E9.svg?style=flat-square" alt="Platform: Windows x64" />
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4.svg?style=flat-square" alt=".NET 8.0" />
  </p>

  <p>
    <a href="#download--install">Download</a> ·
    <a href="#features">Features</a> ·
    <a href="#keyboard-shortcuts">Shortcuts</a> ·
    <a href="#data-network--privacy">Privacy</a> ·
    <a href="#architecture">Architecture</a> ·
    <a href="#faq">FAQ</a> ·
    <a href="#building-from-source">Build</a>
  </p>
</div>

---

**Tally** is a free, open-source (**GNU GPLv3**) Windows desktop application built with **.NET 8**, **WPF**, and **MVVM** (`CommunityToolkit.Mvvm`). Designed as a modern, responsive upgrade over classic Steam Achievement Manager alongside a crash-proof multi-game idler, Tally resolves real Steam game titles locally, keeps CPU and RAM overhead minimal, and never asks for your Steam password, 2FA code, browser cookies, or Web API key.

---

## Download & Install

Grab the latest build from [**GitHub Releases**](https://github.com/efeartn/Tally/releases/latest) — choose whichever edition fits your workflow:

- [**Download Setup Installer (`Tally-Setup-win-x64.exe`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Setup-win-x64.exe)
- [**Download Portable Single-File (`Tally-Portable-win-x64.exe`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Portable-win-x64.exe)

### Setup vs. Portable

| Comparison | **Setup Installer** (`Tally-Setup-win-x64.exe`) | **Portable Single-File** (`Tally-Portable-win-x64.exe`) |
| --- | --- | --- |
| **Download Size** | ~48 MB (LZMA2 compressed) | ~155 MB (self-extracting single `.exe`) |
| **Installation** | Standard Windows wizard (Start Menu, optional Desktop shortcut, clean Windows uninstaller) | Zero-install — run directly from any folder or USB drive |
| **Install Footprint** | Unpacked binaries + `.installed` marker | Single self-contained executable |
| **Auto-Update Behavior** | Downloads Setup installer, verifies SHA-256, launches `/CLOSEAPPLICATIONS /RESTARTAPPLICATIONS` | Downloads Portable `.exe`, verifies SHA-256, performs atomic Win32 `File.Replace` self-swap & relaunches |
| **Requirements** | Windows 10 / 11 x64 + local Steam client (self-contained .NET 8 runtime included) | Windows 10 / 11 x64 + local Steam client (self-contained .NET 8 runtime included) |

### Verify Download Checksum (PowerShell)

Every release ships a `SHA256SUMS.txt` manifest. Tally's built-in updater checks SHA-256 automatically; to verify a manual download yourself:

```powershell
Get-FileHash .\Tally-Setup-win-x64.exe -Algorithm SHA256
# or
Get-FileHash .\Tally-Portable-win-x64.exe -Algorithm SHA256
```

Compare the output hash against [`SHA256SUMS.txt`](https://github.com/efeartn/Tally/releases/latest/download/SHA256SUMS.txt).

---

## Features

### Achievement & Stats Manager
- **Real Steam Titles & Local Library Discovery:** Scans local Valve manifests (`libraryfolders.vdf`, `appmanifest_*.acf`, `localconfig.vdf`, `appcache/librarycache`, and `UserGameStatsSchema_*.bin`) and enriches official game names, app types (filtering DLC/Tools/Music out of the default `Games` tab), and modern artwork paths via a transient local `ISteamApps001/008` query (`appId = 0`, never showing "In-Game").
- **Fast Search, Filters & Reveal Hidden:** Instant text search, `All` / `Locked` / `Unlocked` / `Hidden` filters, a **Reveal Hidden** toggle, inline unlock progress bar, and manual AppID loading for any owned app.
- **Explicit Staging & Reliable Commits:** Toggle individual achievements or use **Unlock All** / **Lock All** while pending changes remain highlighted locally until you click **Commit Changes** (or **Discard**). Steam's `StoreStats` / `UserAchievementStored` (`1103`) and `UserStatsStored` (`1102`) callbacks are handled reliably so achievement-only and mixed commits succeed without false timeouts.
- **Numeric Stats Editor & Reset:** Dedicated **Stats** tab for editing integer and float stats with schema-enforced range, increment-only, and server-protected validation, plus **Reset Stats** with explicit confirmation.

### Pure Local Multi-Game Idler
- **Up to 32 Concurrent Games:** Respects Steam's native 32-app simultaneous session limit using isolated `--worker <AppID>` child processes attached to a **Windows Job Object** (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`).
- **Live Session Timers & Auto-Stop:** Per-game elapsed timers, quick default auto-stop presets (`Off`, `30m`, `1h`, `2h`, `4h`) with active selection indicators, per-session timer overrides, and one-click **Stop All**.
- **System Tray Controls:** Minimize to tray with live idling count, quick **Stop All**, and window restore.

### Lightweight Performance (Low CPU & RAM)
- **Compact 48px Top Header UI:** Clean dark interface (`Games` | `Achievements` | `Idler`) with virtualized responsive **Cover Grid** (auto-adjusting columns by window width) and compact **List** toggle—no heavy chrome or bloated controls.
- **Bounded LRU Decoded Image Cache:** Reuses Steam's local `appcache/librarycache` cover art in-place with zero disk duplication and decodes bitmaps at thumbnail width (`240px` headers / `48px` icons) via `IgnoreImageCache` streams capped in a bounded LRU.
- **Zero-Allocation Process Polling & Idle Sleep:** Win32 `CreateToolhelp32Snapshot` runs off the UI thread (skipping ~35 common OS/browser processes), the 1-second idler timer stops completely when 0 games are idling, and leaving the Achievements view immediately releases the worker process so `steamclient64.dll` never lingers in UI RAM.

### Built-In Auto-Updater
- **Startup Check & User Prompt:** Checks GitHub Releases on startup (can be toggled inside the update dialog, skipped per version, or triggered manually via **Updates**) and asks before downloading.
- **Strict Verification & Mode-Aware Apply:** Enforces HTTPS download/checksum URLs, displays release notes and live progress, verifies **SHA-256** strictly against `SHA256SUMS.txt`, and invokes the matching Setup installer or atomic Win32 `File.Replace` portable self-swapper.

### Safety Guardrails & Pure-Local Privacy
- **Live Steam & Running-Game Guard:** Monitors local Steam status and blocks stat/achievement commits whenever a game process (especially **VAC-protected** titles) is running, while ignoring non-game utilities such as **Wallpaper Engine** and **SteamVR**.
- **Zero Logins & Zero Bundled Valve DLLs:** Dynamically loads your already-installed `steamclient64.dll` / `steamclient.dll` at runtime; never collects credentials, tokens, or API keys, and bundles zero proprietary binaries.

---

## Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl+K` | Open Quick Switcher (jump to any game or type a raw Steam AppID) |
| `Enter` *(Quick Switcher)* | Open selected game in Achievements & Stats Manager |
| `Shift+Enter` *(Quick Switcher)* | Toggle Idler on the selected game |
| `Enter` *(AppID inputs)* | Open AppID in Library toolbar or start idling in Idler toolbar |
| `F5` | Refresh local Steam library & metadata |
| `Esc` | Close active modal (`Quick Switcher`, `Reset Confirmation`, or non-downloading `Update` dialog) |

---

## Data, Network & Privacy

Tally runs locally on your machine with **zero telemetry, zero analytics, and zero Steam authentication**:

| Location / Endpoint | Purpose |
| --- | --- |
| `%LocalAppData%\Tally\settings.json` | Persists grid/list view preference, auto-update toggle, and skipped update tag. |
| `%LocalAppData%\Tally\cache\app_metadata.json` | Caches locally resolved Steam game names, app types, and artwork paths for instant offline startup. |
| `%LocalAppData%\Tally\cache\headers` & `icons` | Caches missing Steam cover headers/achievement icons fetched from Steam's public CDN (only when absent from local `appcache/librarycache`). |
| `api.github.com/repos/efeartn/Tally/releases/latest` | Checks GitHub Releases for newer versions and verified release downloads. |

---

## Architecture

```text
Tally.exe (WPF UI / Parent Host)
 ├── Tally.Core (Cross-platform models, VDF parsers, library/metadata cache, updater, idler logic)
 └── Platform/Windows/ (Isolated behind Tally.Core/Abstractions/ interfaces)
      ├── WindowsJobObject             (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE)
      ├── WindowsWorkerSupervisor      (JSON-RPC over UTF-8 stdin/stdout)
      ├── WindowsSteamMetadataResolver (Transient --resolve-apps helper, appId = 0)
      ├── WindowsGameProcessGuard      (Zero-alloc CreateToolhelp32Snapshot VAC & game guard)
      ├── WindowsSteamLocator          (HKCU\Software\Valve\Steam discovery)
      ├── WindowsUpdateApplier         (Setup installer launcher / atomic Win32 File.Replace)
      └── WindowsTrayService           (System Tray status & Stop All actions)
            │
            ├──▶ Tally.exe --worker <AppID_1> ──▶ steamclient64.dll (SteamAppId = AppID_1)
            └──▶ Tally.exe --worker <AppID_N> ──▶ steamclient64.dll (SteamAppId = AppID_N)
```

- **Crash-Proof Process Isolation:** Each managed or idled game runs inside a lightweight `--worker <AppID>` child process bound to a **Windows Job Object** with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`. Even if Tally crashes or is killed in Task Manager, Windows terminates every child worker immediately so Steam never retains ghost "In-Game" statuses.
- **Cross-Platform Ready Boundary:** All Windows Registry lookups, P/Invoke Steamworks vtables, Job Objects, updater execution, and tray integration live under `src/Tally.App/Platform/Windows/`, keeping `Tally.Core` cleanly portable.

---

## FAQ

<details>
<summary><strong>Windows SmartScreen shows "Windows protected your PC" — is Tally safe?</strong></summary>

Yes. Tally is 100% open-source under GNU GPLv3, compiled transparently from source in [GitHub Actions CI/Release workflows](.github/workflows/release.yml) with public `SHA256SUMS.txt` checksums. Because community FOSS releases are not signed with an expensive Authenticode EV certificate, Windows SmartScreen can show an unrecognized-app prompt on first launch; click **More info → Run anyway** (and verify the SHA-256 hash if desired).
</details>

<details>
<summary><strong>Setup Installer vs. Portable — which one should I choose?</strong></summary>

- Pick **Setup** (`Tally-Setup-win-x64.exe`, ~48 MB) if you want a regular Windows app with a Start Menu shortcut, clean uninstaller, smaller download, and one-click installer updates.
- Pick **Portable** (`Tally-Portable-win-x64.exe`, ~155 MB) if you want zero installation and a single executable you can move anywhere; built-in updates swap the `.exe` atomically in place.
</details>

<details>
<summary><strong>Can modifying achievements or stats trigger a VAC ban?</strong></summary>

Tally interacts strictly through Valve's local `ISteamUserStats` interface while games are closed and enforces a live running-game guard that blocks commits if a game process (especially VAC-protected titles) is detected. **Never unlock achievements or modify stats while any game—especially a VAC or anti-cheat protected game—is running.** You remain solely responsible for how you use Tally with your Steam account.
</details>

<details>
<summary><strong>Do tools like Wallpaper Engine or SteamVR block commits?</strong></summary>

No. Tally explicitly excludes **Wallpaper Engine**, **SteamVR**, and **Steamworks Common Redistributables** from the running-game commit block even when they are installed in your Steam library.
</details>

<details>
<summary><strong>How do in-app updates work?</strong></summary>

On startup (after ~1.2 seconds, non-blocking) or when you click **Updates**, Tally queries GitHub's latest release endpoint, compares semantic versions, prompts you with release notes, downloads the Setup or Portable package matching your installation mode, verifies its SHA-256 hash against `SHA256SUMS.txt`, and applies it automatically. Unchecking *"Check for updates automatically on startup"* or clicking **Skip** persists cleanly to `%LocalAppData%\Tally\settings.json`.
</details>

---

## Building from Source

### Prerequisites

- **Windows 10 / 11 (x64)**
- **.NET 8 SDK** (`8.0.x`)
- **Inno Setup 6** (optional; only required to compile `Tally-Setup-win-x64.exe`)
- **Steam Desktop Client** installed locally (runtime only; all 37 unit/integration tests run headlessly without Steam)

### Commands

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

## Non-Affiliation & Safety Disclaimer

- **Non-Affiliation:** Tally is an independent open-source project and is **not affiliated with, endorsed by, or connected to Valve Corporation or Steam**. Steam and Valve are trademarks of Valve Corporation.
- **Disclaimer:** Provided AS IS under GNU GPLv3 without warranty. Never run stat/achievement edits while a game—especially a **VAC-protected** or third-party anti-cheat game—is running. You are solely responsible for all actions taken on your Steam account.

---

## License

Tally is free software licensed under the **GNU General Public License v3.0 or later (`GPL-3.0-or-later`)**. See [LICENSE](LICENSE) for full details and [CHANGELOG.md](CHANGELOG.md) for version history.
