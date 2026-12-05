<div align="center">
  <img src="assets/tally-128.png" alt="Tally Logo" width="88" height="88" />
  <h1>Tally</h1>
  <p><strong>Fast, lightweight, pure-local Steam Achievement Manager &amp; Multi-Game Idler for Windows.</strong></p>
  <p>Modern minimalist Obsidian Glass app (Avalonia UI 11 + Skia) — zero logins, zero bundled Valve binaries, zero bloat.</p>

  <p>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPLv3-6366F1.svg?style=flat-square" alt="License: GPL v3" /></a>
    <a href="https://github.com/efeartn/Tally/actions/workflows/ci.yml"><img src="https://github.com/efeartn/Tally/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
    <a href="https://github.com/efeartn/Tally/releases/latest"><img src="https://img.shields.io/github/v/release/efeartn/Tally?style=flat-square&color=10B981" alt="Latest Release" /></a>
    <a href="https://github.com/efeartn/Tally/releases"><img src="https://img.shields.io/github/downloads/efeartn/Tally/total?style=flat-square&color=6366F1" alt="Downloads" /></a>
    <img src="https://img.shields.io/badge/Platform-Windows%20x64-0EA5E9.svg?style=flat-square" alt="Platform: Windows x64" />
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4.svg?style=flat-square" alt=".NET 8.0" />
    <img src="https://img.shields.io/badge/Tests-80%20Passing-10B981.svg?style=flat-square" alt="Tests: 80 Passing" />
  </p>

  <p>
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

**Tally** is a free, open-source (**GNU GPLv3**) Windows desktop application built with **.NET 8**, **Avalonia UI 11** (**Skia**), and **MVVM** (`CommunityToolkit.Mvvm`). Crafted with a sleek **Apple & Raycast Dark Obsidian Glass** aesthetic over classic Steam Achievement Manager alongside an isolated multi-game idler, Tally resolves real Steam titles and cover art locally, features multi-select achievement tickboxes (**Select Mode**), runs smoothly even on low-spec PCs (**Low-RAM & Lite Mode** included), and never asks for your Steam password, 2FA code, browser cookies, or Web API key.

---

## Screenshots

<table>
  <tr>
    <td width="50%" align="center">
      <img src="assets/screenshots/library.png" alt="Games Library Cover Grid" width="100%" />
      <br />
      <strong>Library &amp; Favorites</strong><br />
      <sub>Cover Grid or Compact List, offline-aware playtimes, ★ pinning, local filters, and 1-click Idle toggles.</sub>
    </td>
    <td width="50%" align="center">
      <img src="assets/screenshots/achievements.png" alt="Achievements & Stats Manager" width="100%" />
      <br />
      <strong>Achievements, Select Mode &amp; Timed Drip Unlocker</strong><br />
      <sub>Animated multi-select tickboxes + batch bar (Unlock / Lock / Drip Selected), JSON Backup/Restore, and Commit guardrails.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="assets/screenshots/idler.png" alt="Side-by-Side Multi-Game Idler" width="100%" />
      <br />
      <strong>Side-by-Side Multi-Game Idler &amp; Presets</strong><br />
      <sub>Run up to 32 concurrent sessions with live timers, custom auto-stop, 1-click Saved Presets, and a searchable App Picker.</sub>
    </td>
    <td width="50%" align="center">
      <img src="assets/screenshots/settings.png" alt="Compact Settings Drawer" width="100%" />
      <br />
      <strong>Obsidian Glass Settings Drawer</strong><br />
      <sub>5 live accent swatches, Low-RAM &amp; Lite Mode (disables animations/blur/shadows), close tray policy, and SHA-256 updates.</sub>
    </td>
  </tr>
</table>

---

## Download & Install

Grab the latest release from [**GitHub Releases**](https://github.com/efeartn/Tally/releases/latest) — choose whichever edition fits your workflow:

- [**Download Setup Installer (`Tally-Setup-win-x64.exe`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Setup-win-x64.exe)
- [**Download Portable Single-File (`Tally-Portable-win-x64.exe`)**](https://github.com/efeartn/Tally/releases/latest/download/Tally-Portable-win-x64.exe)

### Setup vs. Portable

| Comparison | **Setup Installer** (`Tally-Setup-win-x64.exe`) | **Portable Single-File** (`Tally-Portable-win-x64.exe`) |
| --- | --- | --- |
| **Download Size** | Compact LZMA2-compressed Setup `.exe` | ~90.5 MB (self-extracting single `.exe`) |
| **Installation** | Standard Windows wizard (Start Menu, optional Desktop shortcut, clean Windows uninstaller) | Zero-install — run directly from any folder or USB drive |
| **Install Footprint** | Unpacked binaries + `.installed` marker | Single self-contained executable |
| **Auto-Update Behavior** | Downloads Setup installer, verifies SHA-256, launches `/CLOSEAPPLICATIONS /RESTARTAPPLICATIONS` | Downloads Portable `.exe`, verifies SHA-256, performs atomic Win32 `File.Replace` self-swap & relaunches |
| **Requirements** | Windows 10 / 11 x64 + local Steam client (self-contained .NET 8 runtime included) | Windows 10 / 11 x64 + local Steam client (self-contained .NET 8 runtime included) |

### Verify Download Checksum (PowerShell)

Every release ships a `SHA256SUMS.txt` manifest. Tally's built-in updater verifies SHA-256 automatically; to verify a manual download yourself:

```powershell
Get-FileHash .\Tally-Setup-win-x64.exe -Algorithm SHA256
# or
Get-FileHash .\Tally-Portable-win-x64.exe -Algorithm SHA256
```

Compare the output hash against [`SHA256SUMS.txt`](https://github.com/efeartn/Tally/releases/latest/download/SHA256SUMS.txt).

---

## Features

### Library, Playtime & Curation
- **Real Steam Titles & Pure-Local Discovery:** Scans `libraryfolders.vdf`, `appmanifest_*.acf`, `localconfig.vdf`, `config/loginusers.vdf`, `appcache/librarycache`, and `UserGameStatsSchema_*.bin`, then enriches official names, ownership, app types, and artwork paths via a transient local `ISteamApps001/008` call (`appId = 0`, never showing "In-Game").
- **Accurate Offline-Aware Playtime:** Combines `Playtime + PlaytimeDisconnected` (and respects `Playtime2wks`), isolates the active local Steam account via `loginusers.vdf` when Steam is offline, and shows `—` with an explanatory tooltip when Steam hasn't cached playtime locally.
- **Pin Favorites & Hide Clutter:** Pin games with `★` to keep favorites first in **Games** and **Idler**, hide unwanted apps locally via right-click context menus, filter by `Games` / `★ Favorites` / `Installed` / `Idling` / `All` / `Hidden`, sort by `Recent` / `A–Z` / `Hours`, and restore all anytime with **Unhide All**.

### Achievement & Stats Manager
- **Fast Search, Filters & Reveal Hidden:** Debounced live search (`Ctrl+F`), `All` / `Locked` / `Unlocked` / `Hidden` filters, **Spoilers** toggle, unlock progress bar, 1-click achievement row toggling, and direct AppID loading.
- **Select Mode (Multi-Select Tickboxes & Batch Actions):** Toggle **Select** (`Ctrl+A` to select all visible) to smoothly open tickboxes on every editable achievement row and reveal the floating batch bar (`Select Visible`, `Clear`, `Unlock Selected (N)`, `Lock Selected (N)`, `Drip Selected (N)`). Server-protected rows are automatically shielded from selection.
- **Explicit Staging & Reliable Commits:** Toggle achievements individually or via batch edits while pending badges stay visible until you click **Commit Changes to Steam** (or **Discard**). Handles `StoreStats` / `UserAchievementStored` (`1103`) and `UserStatsStored` (`1102`) cleanly.
- **Timed / Drip Achievement Unlocker:** Unlock selected ticked, pending, filtered, or all locked achievements gradually over configurable randomized intervals (`1–3600s`) with optional queue shuffling, live progress banner (**Pause** / **Resume** / **Stop Drip**), and automatic safety pauses if Steam closes or a game launches.
- **JSON Backup & Restore:** Export any game's achievements and numeric stats to JSON (**Backup**) and **Restore** snapshots into pending review before committing.
- **Numeric Stats Editor & Reset:** Dedicated **Stats** tab with search and schema-enforced range, increment-only, and server-protected validation, plus **Reset Stats** with explicit confirmation.

### Pure Local Multi-Game Idler
- **Side-by-Side Split View & 1-Click Presets:** Search, filter, and multi-select games directly inside the **Idler** tab (`Start Selected (N)`), save reusable **Idler Presets** (*Card Farm*, *Night Idle*), or add any raw AppID immediately.
- **Up to 32 Concurrent Games & Custom Auto-Stop:** Enforces Steam's 32-app concurrent cap using isolated `--worker <AppID>` child processes attached to a **Windows Job Object** (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`), with preset timers (`Off`, `30m`, `1h`, `2h`, `4h`), custom minute durations (`0–1440m`), per-session overrides, and **Stop All**.
- **Configurable System Tray & Close Behavior:** Choose smart tray-while-idling, always minimize to tray, or always exit via **Settings**.

### Lightweight Performance & Built-In Updates
- **Obsidian Glass UI Built to Scale Across Hardware:** Unified `52px` borderless header with segmented navigation (`Library` | `Manager` | `Idler`), virtualized Cover Grid & Compact List toggle, hardware-accelerated Skia transitions, embedded **Inter** font, crisp vector icons, and 120ms debounced search.
- **Settings Drawer (`⚙`) & Low-RAM / Lite Mode:** Live-switch 5 accent themes (`Indigo`, `Emerald`, `Sky`, `Violet`, `Amber`) or enable **Low-RAM & Lite Mode** to immediately disable UI animations/transitions, turn off window blur (`Mica` / `AcrylicBlur`) and drop shadows, switch to solid obsidian surfaces, and shrink Skia LRU bitmap caches (`64`/`96` entries at `220px`/`48px`).
- **Built-In Verified Auto-Updater:** Checks GitHub Releases on launch (toggleable), displays release notes & download progress, verifies **SHA-256** strictly against `SHA256SUMS.txt` over HTTPS, and applies matching Setup or Portable updates automatically.

---

## Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl+K` | Open Quick Switcher (jump to any game or type a raw Steam AppID) |
| `Ctrl+F` | Focus active view's search box (`Games`, `Achievements`, `Stats`, or `Idler` Picker) |
| `Ctrl+A` *(Select Mode)* | Select all visible editable achievements when Select Mode is active |
| `Enter` *(Quick Switcher)* | Open selected game in Achievements & Stats Manager |
| `Ctrl+Enter` *(Quick Switcher)* | Toggle Idler on the selected game |
| `Enter` *(Inputs)* | Apply AppID, custom auto-stop minutes, or preset name input |
| `F5` | Refresh local Steam library & metadata |
| `Esc` | Close active modal (`Quick Switcher`, `Drip Unlocker`, `Reset Confirmation`, non-downloading `Update`) or Settings drawer |

---

## Data, Network & Privacy

Tally runs locally on your machine with **zero telemetry, zero analytics, and zero Steam authentication**:

| Location / Endpoint | Purpose |
| --- | --- |
| `%LocalAppData%\Tally\settings.json` | Persists view/sort preferences, accent preset, Low-RAM Mode, close/tray behavior, pinned favorites, hidden apps, saved idler presets, and update settings. |
| `%LocalAppData%\Tally\cache\app_metadata.json` | Caches locally resolved Steam game names, app types, and artwork paths for instant offline startup. |
| `%LocalAppData%\Tally\cache\headers` & `icons` | Caches missing Steam cover headers/achievement icons fetched from Steam's public CDN (only when absent from local `appcache/librarycache`). |
| `api.github.com/repos/efeartn/Tally/releases/latest` | Checks GitHub Releases for newer versions and verified release downloads. |

---

## Architecture

```text
Tally.exe (Avalonia UI 11 + Skia Host)
 ├── Tally.Core (Cross-platform models, VDF parsers, library/metadata cache, backup, drip planner, updater, idler)
 └── Platform/Windows/ (Isolated behind Tally.Core/Abstractions/ interfaces)
      ├── WindowsJobObject             (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE)
      ├── WindowsWorkerSupervisor      (JSON-RPC over UTF-8 stdin/stdout)
      ├── WindowsSteamMetadataResolver (Transient --resolve-apps helper, appId = 0)
      ├── WindowsGameProcessGuard      (Zero-alloc CreateToolhelp32Snapshot VAC & game guard)
      ├── WindowsSteamLocator          (HKCU\Software\Valve\Steam discovery)
      ├── AvaloniaFileDialogService    (JSON backup open/save via StorageProvider)
      ├── WindowsUpdateApplier         (Setup installer launcher / atomic Win32 File.Replace)
      └── WindowsTrayService           (Avalonia native TrayIcon status & Stop All actions)
            │
            ├──▶ Tally.exe --worker <AppID_1> ──▶ steamclient64.dll (SteamAppId = AppID_1)
            └──▶ Tally.exe --worker <AppID_N> ──▶ steamclient64.dll (SteamAppId = AppID_N)
```

- **Crash-Proof Process Isolation:** Each managed or idled game runs inside a lightweight `--worker <AppID>` child process bound to a **Windows Job Object** with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`. Even if Tally crashes or is terminated in Task Manager, Windows ends every worker immediately so Steam never retains ghost "In-Game" statuses.
- **Cross-Platform Ready Boundary:** All Windows Registry lookups, P/Invoke Steamworks vtables, Job Objects, file dialogs, updater execution, and tray integration live under `src/Tally.App/Platform/Windows/`, keeping `Tally.Core` cleanly portable.

---

## FAQ

<details>
<summary><strong>Windows SmartScreen shows "Windows protected your PC" — is Tally safe?</strong></summary>

Yes. Tally is 100% open-source under GNU GPLv3, compiled transparently from source in [GitHub Actions CI/Release workflows](.github/workflows/release.yml) with public `SHA256SUMS.txt` checksums. Because community FOSS releases are not signed with an expensive Authenticode EV certificate, Windows SmartScreen can show an unrecognized-app prompt on first launch; click **More info → Run anyway** (and verify the SHA-256 hash if desired).
</details>

<details>
<summary><strong>Setup Installer vs. Portable — which one should I choose?</strong></summary>

- Pick **Setup** (`Tally-Setup-win-x64.exe`) if you want a regular Windows app with a Start Menu shortcut, clean uninstaller, smaller LZMA2 download, and one-click installer updates.
- Pick **Portable** (`Tally-Portable-win-x64.exe`, ~90.5 MB) if you want zero installation and a single executable you can move anywhere; built-in updates swap the `.exe` atomically in place.
</details>

<details>
<summary><strong>Can modifying achievements or stats trigger a VAC ban?</strong></summary>

Tally interacts strictly through Valve's local `ISteamUserStats` interface while games are closed and enforces a live running-game guard that blocks commits (and automatically pauses Drip Unlock) if a game process—especially a VAC-protected title—is detected. **Never unlock achievements or modify stats while any game—especially a VAC or anti-cheat protected game—is running.** You remain solely responsible for how you use Tally with your Steam account.
</details>

<details>
<summary><strong>Do tools like Wallpaper Engine or SteamVR block commits?</strong></summary>

No. Tally explicitly excludes **Wallpaper Engine**, **SteamVR**, and **Steamworks Common Redistributables** from the running-game commit block even when they are installed in your Steam library.
</details>

<details>
<summary><strong>How do in-app updates work?</strong></summary>

On startup (after ~1.2 seconds, non-blocking) or when you click **Check for Updates Now** inside **Settings (`⚙`)**, Tally queries GitHub's latest release endpoint, compares semantic versions, prompts you with release notes, downloads the Setup or Portable package matching your installation mode, verifies its SHA-256 hash against `SHA256SUMS.txt`, and applies it automatically. Unchecking *"Auto-check GitHub Releases on launch"* or clicking **Skip** persists cleanly to `%LocalAppData%\Tally\settings.json`.
</details>

---

## Building from Source

### Prerequisites

- **Windows 10 / 11 (x64)**
- **.NET 8 SDK** (`8.0.x`)
- **Inno Setup 6** (optional; only required to compile `Tally-Setup-win-x64.exe`)
- **Steam Desktop Client** installed locally (runtime only; all 80 unit, headless Avalonia & integration tests run cleanly without Steam)

### Commands

```powershell
# Restore & build Release
dotnet restore Tally.sln
dotnet build Tally.sln -c Release --no-restore

# Run unit, XAML & Windows Job Object integration tests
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
