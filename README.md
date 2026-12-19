<div align="center">
  <img src="assets/tally-128.png" alt="Tally Logo" width="88" height="88" />
  <h1>Tally</h1>
  <p><strong>Fast, lightweight, pure-local Steam Achievement Manager &amp; Multi-Game Idler for Windows, macOS &amp; Linux.</strong></p>
  <p>Modern minimalist Obsidian Glass app (Avalonia UI 11 + Skia) — zero logins, zero bundled Valve binaries, zero bloat.</p>

  <p>
    <a href="https://efeartn.github.io/Tally/"><img src="https://img.shields.io/badge/Website-Open%20Site-6366F1.svg?style=flat-square" alt="Open Website" /></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPLv3-6366F1.svg?style=flat-square" alt="License: GPL v3" /></a>
    <a href="https://github.com/efeartn/Tally/actions/workflows/ci.yml"><img src="https://github.com/efeartn/Tally/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
    <a href="https://github.com/efeartn/Tally/releases/latest"><img src="https://img.shields.io/github/v/release/efeartn/Tally?style=flat-square&color=10B981" alt="Latest Release" /></a>
    <a href="https://github.com/efeartn/Tally/releases"><img src="https://img.shields.io/github/downloads/efeartn/Tally/total?style=flat-square&color=6366F1" alt="Downloads" /></a>
    <img src="https://img.shields.io/badge/Platform-Windows%20%C2%B7%20macOS%20%C2%B7%20Linux-0EA5E9.svg?style=flat-square" alt="Platform: Windows, macOS, Linux" />
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4.svg?style=flat-square" alt=".NET 8.0" />
    <img src="https://img.shields.io/badge/Tests-104%20Passing-10B981.svg?style=flat-square" alt="Tests: 104 Passing" />
  </p>

  <p>
    <a href="https://efeartn.github.io/Tally/"><strong>Open Website ↗</strong></a> ·
    <a href="#screenshots">Screenshots</a> ·
    <a href="#download--install">Download</a> ·
    <a href="#features">Features</a> ·
    <a href="#keyboard-shortcuts">Shortcuts</a> ·
    <a href="#data-network--privacy">Privacy</a> ·
    <a href="#architecture">Architecture</a> ·
    <a href="#faq">FAQ</a> ·
    <a href="#building-from-source">Build</a>
  </p>

  <br />
  <img src="assets/screenshots/library.png" alt="Tally Games Library View" width="880" />
</div>

---

**Tally** is a free, open-source (**GNU GPLv3**) desktop application for **Windows, macOS, and Linux** built with **.NET 8**, **Avalonia UI 11** (**Skia**), and **MVVM** (`CommunityToolkit.Mvvm`). Crafted with a sleek **Apple & Raycast Dark Obsidian Glass** aesthetic over classic Steam Achievement Manager alongside an isolated multi-game idler, Tally resolves real Steam titles and cover art locally, features multi-select achievement tickboxes (**Select Mode**), runs smoothly even on low-spec machines (**Low-RAM & Lite Mode** included), and never asks for your Steam password, 2FA code, browser cookies, or Web API key.

---

## Screenshots

<table>
  <tr>
    <td width="50%" align="center">
      <img src="assets/screenshots/library.png" alt="Games Library Cover Grid" width="100%" />
      <br />
      <strong>Library &amp; Favorites</strong><br />
      <sub>Pin favorites, check playtime, and start or stop idling from the cover grid.</sub>
    </td>
    <td width="50%" align="center">
      <img src="assets/screenshots/achievements.png" alt="Achievements & Stats Manager" width="100%" />
      <br />
      <strong>Achievements, Select Mode &amp; Timed Drip Unlocker</strong><br />
      <sub>Sort by unlock status or title, filter the list, and review selected achievements before committing.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="assets/screenshots/idler.png" alt="Side-by-Side Multi-Game Idler" width="100%" />
      <br />
      <strong>Side-by-Side Multi-Game Idler &amp; Presets</strong><br />
      <sub>Use Select All to fill the remaining slots with matching games, up to 32 active sessions.</sub>
    </td>
    <td width="50%" align="center">
      <img src="assets/screenshots/settings.png" alt="Compact Settings Drawer" width="100%" />
      <br />
      <strong>Obsidian Glass Settings Drawer</strong><br />
      <sub>Enable Low-RAM Mode, check artwork disk usage, clear either cache, or open the app data folder.</sub>
    </td>
  </tr>
</table>

---

## Download & Install

Grab the latest release from [**GitHub Releases**](https://github.com/efeartn/Tally/releases/latest) — choose whichever platform package fits your system:

### Windows (x64)
- [**Download Setup Installer (`Tally-Setup-win-x64.exe`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Setup-win-x64.exe)
- [**Download Portable Single-File (`Tally-Portable-win-x64.exe`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Portable-win-x64.exe)

### macOS (Apple Silicon & Intel)
- [**Download macOS Apple Silicon (`Tally-macOS-arm64.dmg`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-macOS-arm64.dmg)
- [**Download macOS Intel (`Tally-macOS-x64.dmg`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-macOS-x64.dmg)

### Linux (x64 & ARM64)
- [**Download Linux x64 AppImage (`Tally-Linux-x64.AppImage`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Linux-x64.AppImage)
- [**Download Linux x64 Archive (`Tally-Linux-x64.tar.gz`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Linux-x64.tar.gz)
- [**Download Linux ARM64 Archive (`Tally-Linux-arm64.tar.gz`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Linux-arm64.tar.gz)

### Package Comparison

| Platform | Package | Install / Run Behavior | Auto-Update Behavior |
| --- | --- | --- | --- |
| **Windows x64** | `Tally-Setup-win-x64.exe` | Inno Setup wizard (Start Menu, optional Desktop icon, clean uninstaller) | Downloads Setup `.exe`, verifies SHA-256, launches `/CLOSEAPPLICATIONS /RESTARTAPPLICATIONS` |
| **Windows x64** | `Tally-Portable-win-x64.exe` | Zero-install single executable (~95 MB) | Downloads Portable `.exe`, verifies SHA-256, atomic Win32 `File.Replace` self-swap |
| **macOS Apple Silicon** | `Tally-macOS-arm64.dmg` | Drag `Tally.app` to Applications (~84 MB binary inside `.dmg`) | Downloads `.dmg`, verifies SHA-256, opens `.dmg` to replace `Tally.app` |
| **macOS Intel / Rosetta** | `Tally-macOS-x64.dmg` | Drag `Tally.app` to Applications (~77 MB binary inside `.dmg`; also matches x86_64 Steam under Rosetta 2) | Downloads `.dmg`, verifies SHA-256, opens `.dmg` to replace `Tally.app` |
| **Linux x64** | `Tally-Linux-x64.AppImage` | `chmod +x Tally-Linux-x64.AppImage && ./Tally-Linux-x64.AppImage` | Downloads `.AppImage`, verifies SHA-256, atomically swaps & relaunches |
| **Linux x64 / ARM64** | `Tally-Linux-x64.tar.gz` / `Tally-Linux-arm64.tar.gz` | Extract archive containing `Tally`, `.desktop`, icons & license | Downloads `.tar.gz`, verifies SHA-256, extracts & swaps binary cleanly |

> All builds bundle a self-contained **.NET 8** runtime and require only a local desktop **Steam** installation.

### Verify Download Checksums

Every release ships a unified [`SHA256SUMS.txt`](https://github.com/efeartn/Tally/releases/latest/download/SHA256SUMS.txt) manifest. Tally's built-in updater verifies SHA-256 automatically; to verify a manual download yourself:

```powershell
# Windows (PowerShell)
Get-FileHash .\Tally-Setup-win-x64.exe -Algorithm SHA256
# or
Get-FileHash .\Tally-Portable-win-x64.exe -Algorithm SHA256
```

```bash
# macOS
shasum -a 256 Tally-macOS-arm64.dmg

# Linux
sha256sum Tally-Linux-x64.AppImage
```

---

## Features

### Library, Playtime & Curation
- **Real Steam Titles & Pure-Local Discovery:** Scans `libraryfolders.vdf`, `appmanifest_*.acf`, `localconfig.vdf`, `config/loginusers.vdf`, `appcache/librarycache`, and `UserGameStatsSchema_*.bin`, then enriches official names, ownership, app types, and artwork paths via a transient local `ISteamApps001/008` call (`appId = 0`, never showing "In-Game").
- **Accurate Offline-Aware Playtime:** Combines `Playtime + PlaytimeDisconnected` (and respects `Playtime2wks`), isolates the active local Steam account via `loginusers.vdf` when Steam is offline, and shows `—` with an explanatory tooltip when Steam hasn't cached playtime locally.
- **Pin Favorites & Hide Clutter:** Pin games with `★` to keep favorites first in **Games** and **Idler**, hide unwanted apps locally via right-click context menus, filter by `Games` / `★ Favorites` / `Installed` / `Idling` / `All` / `Hidden`, sort by `Recent` / `A–Z` / `Hours`, and restore all anytime with **Unhide All**.

### Achievement & Stats Manager
- Search achievements with `Ctrl+F`, filter by **Locked**, **Unlocked**, or **Hidden**, and check the match count. Sort by **Default**, **Locked First**, **Unlocked First**, or **A–Z** without losing your selections. **Spoilers** reveals hidden descriptions.
- In **Stats**, a **Pending** badge marks valid edits for review before you commit or discard them.
- **Select Mode (Multi-Select Tickboxes & Batch Actions):** Toggle **Select** (`Ctrl+A` to select all visible) to smoothly open tickboxes on every editable achievement row and reveal the floating batch bar (`Select Visible`, `Clear`, `Unlock Selected (N)`, `Lock Selected (N)`, `Drip Selected (N)`). Server-protected rows are automatically shielded from selection.
- **Explicit Staging & Reliable Commits:** Toggle achievements individually or via batch edits while pending badges stay visible until you click **Commit Changes to Steam** (or **Discard**). Handles `StoreStats` / `UserAchievementStored` (`1103`) and `UserStatsStored` (`1102`) cleanly.
- **Timed / Drip Achievement Unlocker:** Unlock selected ticked, pending, filtered, or all locked achievements gradually over configurable randomized intervals (`1–3600s`) with optional queue shuffling, live progress banner (**Pause** / **Resume** / **Stop Drip**), and automatic safety pauses if Steam closes or a game launches.
- **JSON Backup & Restore:** Export any game's achievements and numeric stats to JSON (**Backup**) and **Restore** snapshots into pending review before committing.
- **Numeric Stats Editor & Reset:** Dedicated **Stats** tab with search and schema-enforced range, increment-only, and server-protected validation, plus **Reset Stats** with explicit confirmation.

### Pure Local Multi-Game Idler
- Filter the **Idler** picker and check the match count. **Select All** adds visible games in order until your selections and active sessions reach 32. Choose **Start Selected** to begin, save a preset for later, or enter an AppID directly.
- **Up to 32 Concurrent Games & Custom Auto-Stop:** Enforces Steam's 32-app concurrent cap using isolated `--worker <AppID>` child processes guarded by a **Windows Job Object** (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`), stdin EOF monitoring, and a cross-platform `--parent-pid` watchdog (`getppid()`), with preset timers (`Off`, `30m`, `1h`, `2h`, `4h`), custom minute durations (`0–1440m`), per-session overrides, and **Stop All**.
- **Configurable System Tray & Close Behavior:** Choose smart tray-while-idling, always minimize to tray, or always exit via **Settings** (with automatic fallback to minimizing on tray-less Linux desktop environments).

### Lightweight Performance & Built-In Updates
- **Obsidian Glass UI Built to Scale Across Hardware:** Unified `52px` header with native macOS traffic-light chrome or borderless Windows/Linux window chrome, segmented navigation (`Library` | `Manager` | `Idler`), virtualized Cover Grid & Compact List toggle, hardware-accelerated Skia transitions, embedded **Inter** font, crisp vector icons, and 120ms debounced search.
- **Settings Drawer (`⚙`) & Low-RAM / Lite Mode:** Live-switch 5 accent themes (`Indigo`, `Emerald`, `Sky`, `Violet`, `Amber`) or enable **Low-RAM & Lite Mode** to immediately disable UI animations/transitions, turn off window blur (`Mica` / `AcrylicBlur`) and drop shadows across panels/modals/batch bars, switch to solid obsidian surfaces, and shrink Skia LRU bitmap caches (`64`/`96` entries at `220px`/`48px`).
- **Built-In Verified Auto-Updater:** Checks GitHub Releases on launch (toggleable), displays release notes & download progress, verifies **SHA-256** strictly against `SHA256SUMS.txt` over HTTPS, and applies matching Setup, Portable, DMG, AppImage, or `.tar.gz` updates automatically.

---

## Keyboard Shortcuts

*(On macOS, Tally shows `⌘` badges and accepts `Cmd` alongside `Ctrl`.)*

| Shortcut | Action |
| --- | --- |
| `Ctrl+1` / `⌘1` | Open Library |
| `Ctrl+2` / `⌘2` | Open Manager |
| `Ctrl+3` / `⌘3` | Open Idler |
| `Ctrl+K` / `⌘K` | Open Quick Switcher (jump to any game or type a raw Steam AppID) |
| `Ctrl+F` / `⌘F` | Focus active view's search box (`Games`, `Achievements`, `Stats`, or `Idler` Picker) |
| `Ctrl+S` / `⌘S` | Commit staged achievement/stat edits to Steam when changes are pending |
| `Ctrl+A` / `⌘A` *(Select Mode)* | Select all visible editable achievements when Select Mode is active |
| `Enter` *(Quick Switcher)* | Open selected game in Achievements & Stats Manager |
| `Ctrl+Enter` / `⌘Enter` *(Quick Switcher)* | Toggle Idler on the selected game |
| `Enter` *(Inputs)* | Apply AppID, custom auto-stop minutes, or preset name input |
| `F5` / `Ctrl+R` / `⌘R` | Refresh local Steam library & metadata |
| `Esc` | Close active modal (`Quick Switcher`, `Drip Unlocker`, `Reset Confirmation`, non-downloading `Update`) or Settings drawer |

---

## Data, Network & Privacy

Use **Settings → Open AppData Folder** to find your files. Settings also shows how much disk space Tally's artwork uses. **Clear Artwork Memory Cache** releases cached images from memory. **Clear Disk Artwork Cache** removes downloaded headers and icons while preserving settings, metadata, and Steam's own files. Tally can download missing artwork again as you browse.

Tally runs locally on your machine with **zero telemetry, zero analytics, and zero Steam authentication**. Per-user configuration and artwork caches follow native OS conventions (`%LocalAppData%\Tally` on Windows, `~/Library/Application Support/Tally` on macOS, `$XDG_DATA_HOME/Tally` or `~/.local/share/Tally` on Linux):

| Location / Endpoint | Purpose |
| --- | --- |
| `<AppData>/Tally/settings.json` | Persists view/sort preferences, accent preset, Low-RAM Mode, close/tray behavior, pinned favorites, hidden apps, saved idler presets, and update settings. |
| `<AppData>/Tally/cache/app_metadata.json` | Caches locally resolved Steam game names, app types, and artwork paths for instant offline startup. |
| `<AppData>/Tally/cache/headers` & `icons` | Caches missing Steam cover headers/achievement icons fetched from Steam's public CDN (only when absent from local `appcache/librarycache`). |
| `api.github.com/repos/efeartn/Tally/releases/latest` | Checks GitHub Releases for newer versions and verified release downloads. |

---

## Architecture

```text
Tally (Avalonia UI 11 + Skia Host, net8.0)
 ├── Tally.Core (Cross-platform models, VDF parsers, library/metadata cache, backup, drip planner, updater, idler)
 └── src/Tally.App/Platform/ (Isolated behind Tally.Core/Abstractions/ interfaces)
      ├── Steam/
      │    ├── NativeSteamClientBridge    (Dynamic vtable + ABI bridge: MSVC Windows vs. Itanium Linux/macOS)
      │    ├── NativeSteamStructs         (pack(8) Windows vs. pack(4) Linux/macOS callback alignment)
      │    └── NativeSteamWrapper         (Safe native interface & UTF-8 string marshaling)
      ├── Windows/
      │    ├── WindowsSteamLocator        (Advapi32 Registry HKCU\Software\Valve\Steam discovery)
      │    ├── WindowsJobObject           (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE)
      │    └── NativeMethods              (Win32 Toolhelp32, Advapi32, Kernel32 P/Invokes)
      ├── Unix/
      │    ├── MacSteamLocator            (~/Library/Application Support/Steam & steamclient.dylib)
      │    ├── LinuxSteamLocator          (Native, Flatpak, Snap & TALLY_STEAM_PATH / TALLY_STEAMCLIENT_PATH)
      │    └── UnixNativeMethods          (libc getppid(), macOS libproc enumeration)
      └── Cross-Platform Services
           ├── ProcessWorkerSupervisor      (JSON-RPC over stdin/stdout + Job Object + stdin EOF + --parent-pid watchdog)
           ├── ProcessSteamMetadataResolver (Transient --resolve-apps helper, appId = 0)
           ├── CrossPlatformGameProcessGuard(Toolhelp32 /proc Wine+Proton / libproc VAC & game guard)
           ├── CrossPlatformUpdateApplier   (Setup / Portable swap / DMG / AppImage & tar.gz updater)
           ├── DesktopTrayService           (Native Avalonia TrayIcon with tray-less Linux fallback)
           └── AvaloniaFileDialogService    (JSON backup open/save via StorageProvider)
            │
            ├──▶ Tally --worker <AppID_1> --parent-pid <PID> ──▶ local steamclient lib (SteamAppId = AppID_1)
            └──▶ Tally --worker <AppID_N> --parent-pid <PID> ──▶ local steamclient lib (SteamAppId = AppID_N)
```

- **Crash-Proof Process Isolation:** Each managed or idled game runs inside a lightweight `--worker <AppID>` child process monitored via Windows Job Objects (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`), stdin pipe EOF, and a `--parent-pid` watchdog. If the UI host crashes or is force-killed on Windows, macOS, or Linux, workers exit cleanly so Steam never retains ghost "In-Game" statuses.
- **True Multi-OS ABI Bridge:** No Valve binary is ever bundled. `NativeSteamClientBridge` loads `steamclient64.dll` / `steamclient.dylib` / `steamclient.so` directly from your local Steam client and adjusts vtable overload slots, `GetSteamID` register/sret returns, and callback struct packing per OS ABI.

---

## FAQ

<details>
<summary><strong>Windows SmartScreen shows "Windows protected your PC" — is Tally safe?</strong></summary>

Yes. Tally is 100% open-source under GNU GPLv3, compiled transparently from source in [GitHub Actions CI/Release workflows](.github/workflows/release.yml) with public `SHA256SUMS.txt` checksums. Because community FOSS releases are not signed with an expensive Authenticode EV certificate, Windows SmartScreen can show an unrecognized-app prompt on first launch; click **More info → Run anyway** (and verify the SHA-256 hash if desired).
</details>

<details>
<summary><strong>macOS Gatekeeper / Apple Silicon vs. Intel Steam — which `.dmg` should I use?</strong></summary>

Tally's macOS bundles are open-source and ad-hoc signed (`codesign --force --deep --sign -`), not Apple Developer-notarized. On first launch, right-click `Tally.app` → **Open** (or allow it in **System Settings → Privacy & Security**).

- **Apple Silicon Macs (`M1/M2/M3/M4`):** Download `Tally-macOS-arm64.dmg` if you run Steam's native Apple Silicon client. If your installed Steam client still provides an Intel (`x86_64`-only) `steamclient.dylib`, Tally will alert you and you can either update Steam or use `Tally-macOS-x64.dmg` under Rosetta 2.
- **Intel Macs:** Download `Tally-macOS-x64.dmg`.
</details>

<details>
<summary><strong>Linux: AppImage vs. `.tar.gz`, Flatpak/Snap Steam, and custom paths?</strong></summary>

- **AppImage (`Tally-Linux-x64.AppImage`):** Make executable (`chmod +x Tally-Linux-x64.AppImage`) and run directly. (Requires `libfuse2` / FUSE on distros that don't bundle it, or run with `--appimage-extract-and-run`.)
- **Archive (`Tally-Linux-x64.tar.gz` / `Tally-Linux-arm64.tar.gz`):** Extract and run `./Tally`. Includes `tally.desktop` and icons.
- **Steam Discovery & Custom Overrides:** Tally automatically checks `~/.steam/steam`, `~/.local/share/Steam`, `~/.steam/root`, `~/.steam/debian-installation`, Flatpak (`~/.var/app/com.valvesoftware.Steam/...`), and Snap (`~/snap/steam/common/...`). For non-standard installs, set `TALLY_STEAM_PATH` (or `STEAM_DIR`) and/or `TALLY_STEAMCLIENT_PATH`.
</details>

<details>
<summary><strong>Windows Setup Installer vs. Portable — which one should I choose?</strong></summary>

- Pick **Setup** (`Tally-Setup-win-x64.exe`) if you want a regular Windows app with a Start Menu shortcut, clean uninstaller, smaller LZMA2 download, and one-click installer updates.
- Pick **Portable** (`Tally-Portable-win-x64.exe`, ~95 MB) if you want zero installation and a single executable you can move anywhere; built-in updates swap the `.exe` atomically in place.
</details>

<details>
<summary><strong>Can modifying achievements or stats trigger a VAC ban?</strong></summary>

Tally interacts strictly through Valve's local `ISteamUserStats` interface while games are closed and enforces a live running-game guard (covering native Windows, Linux `/proc` + Wine/Proton, and macOS processes) that blocks commits and automatically pauses Drip Unlock if a game process—especially a VAC-protected title—is detected. **Never unlock achievements or modify stats while any game—especially a VAC or anti-cheat protected game—is running.** You remain solely responsible for how you use Tally with your Steam account.
</details>

<details>
<summary><strong>Do tools like Wallpaper Engine, SteamVR, or SteamLinuxRuntime block commits?</strong></summary>

No. Tally explicitly excludes **Wallpaper Engine**, **SteamVR**, **Steamworks Common Redistributables**, and **SteamLinuxRuntime** helper processes from the running-game commit block even when they are active.
</details>

<details>
<summary><strong>How do in-app updates work?</strong></summary>

On startup (after ~1.2 seconds, non-blocking) or when you click **Check for Updates Now** inside **Settings (`⚙`)**, Tally queries GitHub's latest release endpoint, compares semantic versions, prompts you with release notes, downloads the matching package for your OS, architecture, and install mode, verifies its SHA-256 hash against `SHA256SUMS.txt`, and applies/opens it automatically. Unchecking *"Auto-check GitHub Releases on launch"* or clicking **Skip** persists cleanly to `settings.json`.
</details>

---

## Building from Source

### Prerequisites

- **Windows 10 / 11 (x64)**, **macOS 12+ (`arm64` / `x64`)**, or **Linux (`x64` / `arm64`)**
- **.NET 8 SDK** (`8.0.x`)
- **Inno Setup 6** (Windows only, optional; required to compile `Tally-Setup-win-x64.exe`)
- **Steam Desktop Client** installed locally for runtime use. The test suite runs without Steam.

### Commands

```powershell
# Restore, build Release, and run the test suite (Windows / macOS / Linux)
dotnet restore Tally.sln
dotnet build Tally.sln -c Release --no-restore
dotnet test Tally.sln -c Release --no-build --verbosity normal

# Publish self-contained single-file binaries for any target RID:
# win-x64 | osx-arm64 | osx-x64 | linux-x64 | linux-arm64
dotnet publish src/Tally.App/Tally.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=none -p:DebugSymbols=false -o dist/win-x64

# Windows Setup payload & Inno Setup installer
dotnet publish src/Tally.App/Tally.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false `
  -o dist/setup-payload
"setup" | Set-Content -NoNewline dist/setup-payload/.installed
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\Tally.iss
```

```bash
# macOS / Linux single-file publish example
dotnet publish src/Tally.App/Tally.App.csproj \
  -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:DebugType=none -p:DebugSymbols=false -o dist/linux-x64
```

---

## Non-Affiliation & Safety Disclaimer

- **Non-Affiliation:** Tally is an independent open-source project and is **not affiliated with, endorsed by, or connected to Valve Corporation or Steam**. Steam and Valve are trademarks of Valve Corporation.
- **Disclaimer:** Provided AS IS under GNU GPLv3 without warranty. Never run stat/achievement edits while a game—especially a **VAC-protected** or third-party anti-cheat game—is running. You are solely responsible for all actions taken on your Steam account.

---

## License

Tally is free software licensed under the **GNU General Public License v3.0 or later (`GPL-3.0-or-later`)**. See [LICENSE](LICENSE) for full details and [CHANGELOG.md](CHANGELOG.md) for version history.
