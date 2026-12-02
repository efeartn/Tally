# Changelog

All notable changes to **Tally** are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [0.2.1] - 2026-12-02

Fixes missing game cover artwork and achievement icons, expands in-place local Steam header resolution, and adds UI search, sorting, and interaction refinements.

### Fixed
- **Game Covers & Achievement Icons Not Rendering (`BitmapImageCache`):** Removed incompatible `BitmapCreateOptions.IgnoreImageCache` from stream-loaded `BitmapImage` decoding, which caused `EndInit()` to throw `ArgumentNullException("key")` and blank out all game headers and achievement icons in `v0.2.0`.
- **Modern Nested Steam Header Resolution (`LocalArtworkCacheService`):** Now resolves exact hashed `librarycache/<appId>/<hash>/header.jpg` paths and scans 1-level hashed `librarycache` subdirectories for `header.jpg` / `library_header.jpg` in-place (with traversal protection), plus adds Fastly CDN fallback for achievement icons.
- **Manager Cleanup on Failed Game Load:** Resets stale `_activeManagerAppId` pins when opening an unowned/unavailable AppID fails.

### Improved
- **UI & UX Polish:** Added Library sorting (`Recent`, `A–Z`, `Hours`), filter match status counts (`Showing X of Y entries`), Stats tab search bar, inline `×` clear buttons across search boxes, `Ctrl+F` search focus shortcut, clickable Steam status refresh pill, double-click achievement row toggling, crisp hover borders, darker top gradient scrims on cover tiles, and `Browse Games` / `Quick Switcher` actions in the Idler empty state.
- **HiDPI Decode Crispness:** Increased `BitmapImageCache` decode widths to `320px` (headers) and `64px` (icons).

---

## [0.2.0] - 2026-12-02

A ground-up quality, reliability, and performance overhaul focused on real Steam game titles, a lighter SAM-inspired dark UI, built-in verified auto-updates, and dual Setup + Portable releases.

### Added
- **Real Steam App Name & Metadata Resolver (`--resolve-apps`):** Transient read-only `appId = 0` helper over `ISteamApps001/008` that resolves official game titles, ownership, app types, and modern artwork asset paths without triggering "In-Game" status or keeping `steamclient64.dll` in UI RAM.
- **Offline Metadata Cache (`%LocalAppData%\Tally\cache\app_metadata.json`):** Atomic JSON cache so Tally opens immediately with real game names even before Steam finishes syncing.
- **Built-In Auto-Updater:** Automatically checks GitHub Releases on startup (with manual **Updates** trigger, version **Skip**, and startup toggle), displays release notes and live progress, verifies **SHA-256** strictly against `SHA256SUMS.txt` over HTTPS, and launches the Setup installer or atomic Win32 `File.Replace` portable self-swapper.
- **Dual Distribution Packages:** Shipped both **Setup Installer** (`Tally-Setup-win-x64.exe` built with Inno Setup 6, ~48 MB) and **Portable Single-File** (`Tally-Portable-win-x64.exe`, ~155 MB), each with SHA-256 verification.
- **Lightweight SAM-Inspired Top Bar & Virtualized Cover Grid:** Replaced the heavy 228px left sidebar with a compact 48px header bar, responsive virtualized Cover Grid + List toggle, `Games` / `Installed` / `Idling` / `All` filters (hiding DLC/Tools/Music clutter by default), inline achievement unlock progress bar, and active auto-stop preset indicators.

### Changed & Optimized
- **Low CPU & RAM Usage:** Replaced `Process.GetProcesses()` UI-thread polling with a zero-allocation off-UI-thread Win32 `CreateToolhelp32Snapshot` scan, bounded LRU decoded image cache (`DecodePixelWidth` 240px / 48px with `IgnoreImageCache`), stopped the 1-second idler timer when 0 games are idling, and released manager workers automatically on leaving Achievements.
- **In-Place Local Cover Art:** Reads Steam's `appcache/librarycache/<appId>/header.jpg` directly with zero disk duplication and supports modern hashed Steam CDN cover paths.

### Fixed
- **Achievement Commit Reliability (`StoreStatsAsync`):** Properly handles `UserAchievementStored` (`1103`) alongside `UserStatsStored` (`1102`) with callback draining, preventing false 8-second timeouts on achievement-only commits while still strictly validating stat and reset commits.
- **Game Process Guard False Positives:** Explicitly excludes Wallpaper Engine and SteamVR even when installed as Steam apps in `knownGames`.
- **Updater & Cache Hardening:** Added strict HTTPS checks, `"."`/`".."` path-traversal guards, image magic-byte validation to prevent HTML cache poisoning, UTF-8 BOM + parameterized PowerShell invocation for non-ASCII Windows profiles, and `x64compatible` Inno Setup targeting.

---

## [0.1.0] - 2026-12-02

Initial public open-source release of **Tally** (**GNU GPLv3**).

### Added
- **Pure-Local Architecture:** Registry-based Steam locator (`HKCU\Software\Valve\Steam`), dynamic `steamclient64.dll` vtable/P/Invoke bridge (`SteamClient018`, `ISteamUserStats013`, `ISteamApps001/008`, `ISteamUtils005`), zero logins, and zero bundled Valve binaries.
- **Crash-Proof Multi-Process Isolation:** Isolated per-AppID `--worker <AppID>` processes bound to a Windows Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`) with UTF-8 JSON-RPC over stdin/stdout so crashes never leave ghost "In-Game" statuses.
- **VDF & Binary Schema Engine:** Custom parsers for `libraryfolders.vdf`, `appmanifest_*.acf`, `localconfig.vdf`, and binary `UserGameStatsSchema_*.bin` achievement/stat schemas.
- **Achievement & Stats Manager:** Search, filters, Reveal Hidden, Unlock All / Lock All / Reset Stats, dirty-state staging with Commit/Discard, numeric stat editor, and `Ctrl+K` quick switcher.
- **Multi-Game Idler & Safety Guard:** Idle up to 32 apps concurrently with live elapsed timers, auto-stop timers, System Tray controls, running-game/VAC guard, and automated CI + GitHub Release pipeline.

[0.2.1]: https://github.com/efeartn/Tally/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/efeartn/Tally/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/efeartn/Tally/releases/tag/v0.1.0
