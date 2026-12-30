# Changelog

All notable changes to **Tally** are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [0.9.0] - 2026-12-30

Streamlined UI, dead-code removal, honest control states, higher muted-text contrast, and a VDF parser allocation fix.

### Removed
- **Redundant Library AppID Box & Dead Resources:** Removed the duplicate inline AppID box and Load button from the Library toolbar (use `Ctrl+K` or the empty Manager view), removed the redundant `1h` quick button on active Idler session cards (keeping `+30m`, `∞`, `Manage`, and `Stop`), and pruned unused icons, converters, brushes, styles, commands, and properties across `Tally.App`.

### Improved
- **Cleaner Visual Hierarchy & Row States:** Placed **Clear Memory** and **Clear Disk** side-by-side in Settings with a ghost **Open AppData Folder** button below; lifted `TextMutedBrush` contrast (`#7E889B`); added keyboard `:focus-visible` accent outlines; tinted pending achievement rows with an accent hairline; styled protected achievement rows and active idling picker rows honestly (disabled picker checkboxes, no hover lift); and formatted auto-stop labels cleanly (`Off`, `30m`, `1h`, `1h 30m`).
- **Hot-Path Optimizations:** Replaced multi-pass LINQ counts in `MainViewModel` and `MainViewModel.Library` with single-pass loops, skipped redundant dictionary allocations in `SyncIdlerSessions`, pooled the elevated Windows Steam path buffer in `WindowsSteamLocator`, avoided duplicate `ActiveUser` registry reads, and parsed schema AppIDs with `ReadOnlySpan<char>`.

### Fixed
- **VDF Escaped-String Over-Allocation:** Fixed `TextVdfParser.ReadQuotedString` pre-allocating a `StringBuilder` sized to the entire remaining file whenever a quoted string contained an escape sequence.
- **Disabled Empty-State Actions & Accurate Counts:** Properly disabled `Stop All`, Idler `Clear`, and Select Mode `Clear` when nothing applies; reset `Pending` achievement filter when switching games; guarded `ToggleAchievementItem` while loading; counted only newly-staged changes in `BatchUnlockSelected` / `BatchLockSelected`; and allowed `Esc` to clear focused search boxes.

## [0.8.0] - 2026-12-26

Faster VDF parsing, sharper review workflows for pending changes, quick clipboard & install-folder actions, `+30m` idler extensions, and an interactive screenshot lightbox on the website.

### Added
- **Pending Filter, Invert Selection & Per-Row Revert:** Filter staged achievements with the new `Pending (N)` chip, invert selections in Select Mode, and revert individual pending achievement edits (right-click) or stat edits (`↺` button) without discarding other changes.
- **Clipboard & Install Folder Actions:** Right-click any Library game to **Copy AppID** or **Open Install Folder** (when installed), click the `#AppID` badge in Manager to copy it, and right-click achievements to copy their title or API ID.
- **Idler Timer Extensions & Persisted Preferences:** Extend any running idle session by **+30m** directly from its card. Tally now persists your **Library Sort** order and **Default Auto-Stop Timer** across restarts.
- **Website Lightbox & Interactive Downloads:** Open full-size screenshots in a keyboard-accessible lightbox with Prev/Next navigation, preload inactive preview tabs in the background, click any download card to switch its SHA-256 verification command, and display live package sizes from GitHub Releases.

### Improved
- **Zero-Allocation VDF Fast Path:** Unescaped quoted strings in `TextVdfParser` now slice directly without allocating a `StringBuilder`.
- **O(N) Commits & Smarter Quick Switcher:** Switched post-commit syncing and game lookups to `O(1)` dictionary maps, pooled Windows process path buffers via `ArrayPool<char>.Shared`, pre-sized artwork download streams from `Content-Length`, and updated `Ctrl+K` to hide hidden apps while ranking exact AppID and prefix matches first.

### Fixed
- **Drip Unlock Pause Recovery:** Preserved the current achievement index and avoided re-rolling a full delay when resuming after a safety pause (offline Steam or running game).
- **Idler Header Continuity & Rapid Artwork Recycle:** Reused cached active-session header paths when updating auto-stop timers, and guarded rapid `ArtworkImage` cancellation against disposed token sources.

## [0.7.0] - 2026-12-24

Tally now opens its window before scanning the Steam library. Search and navigation stay available while games and covers load.

### Improved
- Scan local Steam files and load cached metadata in the background. Refreshes preserve your search, favorites, and Idler selections.
- Load local covers in batches, prioritize the first screen, and decode visible images off the UI thread. Low-RAM & Lite Mode keeps its smaller caches and reduced effects.
- Skip redundant metadata writes and list refreshes when Steam returns unchanged information.
- Find downloads, setup instructions, and troubleshooting tips more easily on the redesigned website and GitHub README.

### Fixed
- Prevented another account’s playtime from appearing when the active account has no local configuration.
- Fixed stale artwork on recycled rows and outdated results after refreshing, switching games, or closing Tally.
- Improved detection of mixed-case Steam filenames on case-sensitive filesystems and corrected filtered library counts.
- Made startup tolerant of null preset and metadata entries. Clearing artwork now leaves directories behind a linked cache root untouched.

## [0.6.1] - 2026-12-19

Performance, reliability, and UX polish release following the **v0.6.0** review — introducing batched collection updates, indexed game lookups, pooled/striped artwork downloads, persisted achievement sorting, and Store/NumPad conveniences across Windows, macOS, and Linux.

### Optimized
- **Batched UI Collection Updates (`BulkObservableCollection<T>`):** Replaced per-item `Clear()` + `Add()` loops across Library, Achievements, Stats, Idler, and Quick Switcher collections with single `Reset` notifications to cut layout thrashing during filtering and sorting.
- **O(1) Game Index & Zero-Alloc Timer/Poll Hot Paths (`MainViewModel`):** Added `_gamesByAppId` and cached `_gameModelsSnapshot` so `TickIdlerTimersAsync`, `SyncIdlerSessions`, and `PollEnvironmentAsync`/`Sync` eliminate per-second dictionary allocations and repeated full-library scans.
- **Bounded Striped Locks & Pooled Artwork Downloads (`LocalArtworkCacheService`):** Replaced the unbounded per-path `ConcurrentDictionary<string, SemaphoreSlim>` with a fixed 64-slot striped lock array, pooled read buffers via `ArrayPool<byte>.Shared`, wrote directly to async `FileStream` from `MemoryStream.TryGetBuffer`, and switched `LooksLikeSupportedImage` to `ReadOnlySpan<byte>`.

### Fixed
- **Artwork Cache Hardening & Reset Consistency:** Guarded `GetDiskCacheSizeBytes()` against files vanishing mid-enumeration (`TryGetFileLength`), pruned empty `cache/icons/<appId>` directories during `ClearDiskCache()` (still preserving `.tmp` files and `app_metadata.json`), cleared `BitmapImageCache._failedPaths` on disk cache clear (`ClearAllFailedPaths`), added `_disposed` checks and `CultureInfo.InvariantCulture` KB/MB formatting in `UpdateDiskArtworkSizeAsync`, and fixed singular/plural copy in `ApplyLibraryFilter`.

### Added
- **Persisted Achievement Sort (`AppSettings`):** `AchievementSort` now persists across restarts via backward-compatible `AppSettings.AchievementSort` (default `"Default"`).
- **Stats Match Counter, Store Link & NumPad Shortcuts:** Added `StatsMatchText` (`StatsMatchCount`) on the Stats toolbar, **Open Steam Store Page** (`OpenSteamStorePageCommand`) in Library Grid and Compact List context menus, `Ctrl/Cmd+NumPad1/2/3` section switching alongside `D1/D2/D3`, and expanded automated test coverage to **104 passing tests**.

## [0.6.0] - 2026-12-13

### Added
- Press `Ctrl+1`, `Ctrl+2`, or `Ctrl+3` to open Library, Manager, or Idler. On macOS, you can also use `Cmd`. Update, reset, and drip dialogs block these shortcuts.
- Sort achievements by **Locked First**, **Unlocked First**, or **A–Z**. **Default** restores the game's original order. Sorting and filtering keep your Select Mode choices.
- See how many achievements or picker games match your filters. Edited stats show a **Pending** badge until you commit or discard them.
- Use **Select All** in Idler to fill the remaining slots with visible games. Existing selections and active sessions count toward the 32-game limit.
- Open Tally's app data folder from Settings, check artwork disk usage, and clear downloaded headers and icons separately from the memory cache.

### Fixed
- **Clear Artwork Memory Cache** now leaves downloaded artwork on disk. Both cache actions preserve Steam's library files and Tally's settings and metadata.
- The progress bar and active session timers fit narrow windows without overlapping nearby controls.

### Changed
- Refreshed the README and website screenshots and social preview with the trophy icon and updated controls.

---

## [0.5.2] - 2026-12-12

Visual & polish release introducing **Tally's new Minimalist Obsidian Trophy logo** alongside targeted keyboard, modal, tray, and UI contrast bugfixes across Windows, macOS, and Linux.

### Changed
- **New Minimalist Trophy Brand Identity:** Replaced the previous progress-ring icon with a clean frosted-platinum-to-indigo geometric trophy & emerald spark icon across `assets/tally-master.png`, all multi-resolution PNGs (`16px`–`1024px`), `assets/tally.ico`, `assets/tally.svg`, and `Icon.TallyLogo` in `src/Tally.App/Themes/Icons.axaml`.

### Fixed
- **Avalonia `Ctrl+A` / `Escape` & Modal Shortcut Guards (`MainWindow.axaml.cs`):** Fixed `Ctrl+A` inside `AchievementSearchBox` selecting achievements instead of search text (by checking `FindAncestorOfType<TextBox>` on the visual source instead of `e.Source is not TextBox`), stopped `Escape` from being swallowed when no overlay or Select Mode is active, and blocked global shortcuts (`F5`, `Ctrl+K`, `Ctrl+F`, `Ctrl+R`, `Ctrl+S`, `Ctrl+A`) behind blocking Update/Reset/Drip modals.
- **Tray Async Crash Guard (`App.axaml.cs`):** Wrapped the `async void` UI-thread dispatch in `DesktopTrayService.StopAllRequested` with a `try/catch` guard so background stop-all failures cannot crash the host process.
- **Banner Layout Spacing & Wrapping (`MainWindow.axaml`):** Bound Row 1 banner container visibility to `HasAnyBanner` so no empty 10px gap appears beneath the header when no banners are active, and enabled `TextWrapping="Wrap"` on `GlobalNoticeText`.

### Improved
- **Hover Contrast, Tooltips & Message Polish:** Bound icon and label foregrounds on `Update`, `Drip`, and `Reset Stats` buttons to `$parent[Button].Foreground` for crisp white contrast on solid accent/danger hover fills, added missing `Close` / `Delete preset` tooltips, and replaced `achievement(s)`/`stat(s)`/`game(s)`/`session(s)` strings with natural singular/plural wording.

## [0.5.1] - 2026-12-10

Targeted **v0.5.1** maintenance & polish release resolving GitHub Actions Node.js 20 deprecation warnings and refining layout clipping, contrast, keyboard ergonomics, and header iconography across Windows, macOS, and Linux.

### Fixed
- **GitHub Actions Node.js 24 Native Runtime:** Upgraded CI and Release workflow dependencies from `@v4` (Node 20) to verified Node 24-native majors (`actions/checkout@v7`, `actions/setup-dotnet@v6`, `actions/upload-artifact@v7`, `actions/download-artifact@v8`) in `.github/workflows/ci.yml` and `.github/workflows/release.yml`, eliminating runner deprecation annotations.
- **Title Badge Clipping Prevention:** Switched game, hero header, achievement, and stat title rows in `MainWindow.axaml` from horizontal `StackPanel`s to `<Grid ColumnDefinitions="*,Auto...">` layouts so long names truncate cleanly with ellipsis without pushing `Idling`, `Pending`, `Hidden`, `Protected`, or `AppID` badges off-screen.
- **Chrome Surface & Contrast Fixes:** Added `.chrome-bar` so the header and footer switch to solid opaque obsidian in **Low-RAM & Lite Mode**, added custom `Button.cmd-pill` Obsidian hover/pressed styling for the header Quick Switcher bar (replacing Fluent's default light overlay), set explicit white text selection contrast (`SelectionForegroundBrush`), and corrected `Icon.TallyLogo` in `Icons.axaml` from 3 to 4 vertical bars + diagonal slash.

### Improved
- **Crisp Header Brand Icon & Idler Visuals:** Displays the anti-aliased `tally-64.png` app icon directly in the window header, applies emerald `ray-success-active` highlighting to active idling buttons in Library Compact List View, Idler Picker, and Quick Switcher (`Stop` vs. `Idle`), and adds a direct **Manage** button plus timer tooltips (`1h` / `∞`) on active Idler sessions.
- **Keyboard & Dialog Ergonomics:** Added arrow-key `ScrollIntoView` and an explicit empty-state message inside the Quick Switcher (`HasQuickSwitcherEmpty`), added `Enter` submit in Timed Drip delay inputs (`DripMinDelayBox` / `DripMaxDelayBox`), added a top-right `×` close button on the Reset Confirmation modal, upgraded inline clear/dismiss `×` buttons with `ray-btn` styling & tooltips, added smooth `chip-pill` hover transitions, and added macOS-aware `⌘K` / `⌘R` empty-state and refresh hints.

## [0.5.0] - 2026-12-07

Full cross-platform release expanding **Tally** to **Windows**, **macOS (Apple Silicon & Intel)**, and **Linux (x64 & ARM64)** with ABI-exact Steamworks native bridging, cross-platform process isolation & running-game guards, multi-OS CI & release packaging, responsive UI refinements, and an expanded **90-test** QA suite.

### Added
- **Native macOS & Linux Steam Support (`net8.0`):**
  - Switched both `Tally.App` and `Tally.Tests` to platform-neutral `net8.0`, replaced `Microsoft.Win32.Registry` with direct P/Invoke Win32 `advapi32.dll` registry lookups guarded on Windows, and centralized per-OS storage in `AppDataPaths` (`%LocalAppData%\Tally`, `~/Library/Application Support/Tally`, `$XDG_DATA_HOME/Tally` / `~/.local/share/Tally`).
  - Added `LinuxSteamLocator` (native `~/.steam/steam`, `~/.local/share/Steam`, Flatpak `com.valvesoftware.Steam`, Snap `steam`, plus `TALLY_STEAM_PATH`, `STEAM_DIR`, and `TALLY_STEAMCLIENT_PATH` overrides and `/proc` + `steam.pid` detection) and `MacSteamLocator` (`~/Library/Application Support/Steam`, `Steam.AppBundle/Steam/Contents/MacOS/steamclient.dylib`, `libproc` `steam_osx` detection).
  - Built ABI-exact cross-platform `NativeSteamClientBridge` handling MSVC vs. Itanium GCC/Clang vtable overload ordering (`ISteamUserStats013` `GetStat`/`SetStat` int/float slots), `ISteamUser::GetSteamID()` hidden `sret` vs. direct `RAX`/`X0` register returns, and `VALVE_CALLBACK_PACK_LARGE` (Windows 24-byte, offset 16) vs. `VALVE_CALLBACK_PACK_SMALL` (Linux/macOS 20-byte, offset 12) callback struct layouts, plus sibling `libtier0_s`/`libvstdlib_s` preloading and actionable Apple Silicon vs. Intel Rosetta error reporting.
- **Cross-Platform Process Isolation, Guard, Tray & Updater:**
  - Replaced Windows-only workers with `ProcessWorkerSupervisor` combining Windows Job Objects (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`), stdin EOF monitoring, `--parent-pid` watchdog (`getppid()` + `Process.GetProcessById`), and emergency cleanup so workers never outlive a crashed UI host on any OS.
  - Replaced Windows-only game guard with `CrossPlatformGameProcessGuard` spanning Win32 Toolhelp32, Linux `/proc` (including Proton/Wine Windows `.exe` command-line extraction), and macOS `libproc` paths, with expanded VAC/SteamLinuxRuntime exclusions.
  - Added `DesktopTrayService` (with graceful `IsAvailable` fallback on tray-less Linux window managers, PNG icon on Unix, and `"Quit Tally"` on macOS), `CrossPlatformUpdateApplier` (Inno Setup / Win32 atomic `.exe` swap, macOS DMG launcher, Linux parameterized `/bin/sh` atomic AppImage & `.tar.gz` self-updater + `xdg-open` fallback), and `AvaloniaFileDialogService`.
- **Cross-Platform Packaging, CI Matrix & Multi-OS Release Pipeline:**
  - Added high-res icons (`assets/tally-512.png`, `assets/tally-1024.png`), `packaging/macos/Info.plist.template`, `packaging/linux/tally.desktop`, and `packaging/linux/io.github.efeartn.Tally.metainfo.xml`.
  - Upgraded `.github/workflows/ci.yml` to a 3-OS build/test matrix (`windows-latest`, `macos-latest`, `ubuntu-latest`) and `.github/workflows/release.yml` to publish 7 signed/checksummed artifacts (`Tally-Setup-win-x64.exe`, `Tally-Portable-win-x64.exe`, `Tally-macOS-arm64.dmg`, `Tally-macOS-x64.dmg`, `Tally-Linux-x64.AppImage`, `Tally-Linux-x64.tar.gz`, `Tally-Linux-arm64.tar.gz`) with unified `SHA256SUMS.txt`.

### Improved
- **Cross-Platform Native Chrome & Shortcuts:** Applied macOS traffic-light header insets (`.mac-os`), `PreferSystemChrome` on macOS vs. borderless Obsidian frame with Maximize/Restore icon toggle on Windows/Linux, dynamic `⌘`/`Ctrl` keycap badges & search hints, and working `F5`/`⌘R` (refresh library), `Ctrl+S`/`⌘S` (commit edits), `Enter` (apply AppID / custom auto-stop / preset name), plus Quick Switcher arrow navigation & double-click launch.
- **Visual Polish & Usability:** Added smooth `CardTopScrimBrush` vertical gradients over game cover cards, crisp `StreamGeometry` vector `Icon.Star` favorite buttons, active `RadioButton.chip-pill` highlighting on Library Grid/List and Idler Auto-Stop (`Off`/`30m`/`1h`/`2h`/`4h`) toggles, dynamic Manager hero Idler button (`Idle Game` / `Stop Idling`), inline `×` clear buttons on Achievements, Stats, and Idler Picker search boxes, and informative empty-state cards across Idler & Manager tabs.
- **Settings Drawer & Performance Profiles:** Display live install mode & platform badge (e.g. `Portable · Windows x64`, `AppImage · Linux x64`, `macOS App · macOS Apple Silicon`), report manual update results directly inside the Settings Drawer (`UpdateStatusText`), and extend `.low-ram` style rules so shadows and blur are stripped across drawers, modals, and the floating batch bar (`drawer-panel`, `modal-panel`, `batch-bar`).

### Fixed
- **Window & UI Polish Fixes:** Added missing `.maximized` borderless frame rules (removing rounded outer corners and outline border when maximized), consolidated duplicate AXAML converters into `App.axaml`, made the header `Steam Online`/`Offline` pill clickable to refresh Steam & library state, added a close button (`×`) and wrapping release notes in the Update Modal, and ensured `LocalArtworkCacheService`, `BitmapImageCache`, and `SteamLibraryScanner` preserve case-sensitive paths on Linux while normalizing `/` and `\` subpaths safely.
- **Expanded Cross-Platform Test Suite (`90` Tests):** Added `[WindowsOnlyFact]` platform gating for Windows-specific drive root and Job Object tests plus dedicated tests for native Steamworks ABI offsets/packing (`NativeSteamAbiTests`), Linux/macOS locators (`UnixSteamLocatorTests`), Proton/Unix/Windows game guards (`CrossPlatformGameProcessGuardTests`), cross-platform release asset selection (`GitHubUpdateServiceTests`), macOS/dynamic VM state (`MainViewModelFeaturesTests`), and headless shortcut/layout checks (`MainWindowAxamlTests`).

## [0.4.0] - 2026-12-05

Complete UI framework overhaul migrating from WPF + WinForms to **Avalonia UI 11 (`11.3.23`, .NET 8 + Skia GPU)** with an **Apple & Raycast Dark Obsidian Glass** visual language, smooth animations, **Achievement Select Mode** tickboxes with batch actions & timed drip, and a true **Low-RAM & Lite Mode** for low-spec PCs — while cutting distributed package footprint vs WPF.

### Added
- **Achievement Multi-Select Tickbox Mode (`Select`):** New `Select` toggle in the Achievements toolbar smoothly opens a left tickbox column (`Select-Box` reveal transition) and reveals a floating batch action bar (`Select Visible`, `Clear`, `Unlock Selected (N)`, `Lock Selected (N)`, `Drip Selected (N)`, `Done`) plus `Ctrl+A` to select all visible achievements and `Esc` to exit cleanly. Protected server achievements are automatically guarded against batch ticking.
- **Avalonia UI 11 & Apple/Raycast Obsidian Glass Aesthetic:** Rebuilt the desktop UI from scratch in Avalonia AXAML with a unified `52px` borderless Obsidian header (`Mica` / `AcrylicBlur` vibrancy on Windows 11/10), luminous white-alpha hairline borders, custom `StreamGeometry` vector icons, bundled **Inter** font, Raycast-style `Ctrl+K` floating command palette, and smooth GPU-accelerated micro-transitions.

### Improved
- **Upgraded Low-RAM & Lite Mode:** Toggling **Low-RAM & Lite Mode** in Settings now adds the `.low-ram` performance profile — disabling all UI animations/transitions, removing window transparency blur (`WindowTransparencyLevel.None`), dropping box-shadows, switching to solid obsidian surfaces, and shrinking Skia LRU bitmap caches (`64`/`96` entries at `220px`/`48px`).
- **Leaner Runtime & Package Footprint:** Eliminates WPF (`PresentationCore`/`PresentationFramework`) and WinForms (`System.Windows.Forms` / GDI+) assemblies in favor of Skia-backed Avalonia rendering and native Avalonia `TrayIcon` / `StorageProvider` services.
- **Automated UI & Select Mode Tests:** Ported bitmap cache, accent theme, and headless layout tests to `Avalonia.Headless.XUnit` + `Avalonia.Skia` (80 passing tests total), covering `.select-mode`, `.low-ram` transparency switching, and all 5 accent themes.

### Fixed
- **Manager Footer Scoping:** Scoped the sticky Commit/Discard action bar (`ShowManagerFooter`) strictly to the **Manager** tab so transient feedback banners (such as *"Pending edits discarded."*) no longer carry into **Library** or **Idler** views.
- **Idler App Picker CheckBox Reactivity:** Clicking checkboxes directly in the **Idler** picker now invokes `TogglePickerGameSelectionCommand` so `Start Selected (N)` updates immediately in sync with full-row clicks.

---

## [0.3.0] - 2026-12-04

Fixes playtime calculation & formatting accuracy, introduces an in-tab multi-select Idler App Picker with saved presets & custom auto-stop, adds Favorites/Hide curation, JSON Backup/Restore, Timed/Drip Achievement Unlocker, a compact Settings Drawer with live accent colors & Low-RAM Mode, and refines WPF performance across modest PCs.

### Fixed
- **Playtime Formatting Bug (~10× Incorrect Hours):** Fixed `{hours:0.1}h` custom numeric format strings in `GameItemViewModel.FormatPlaytime` and `MainViewModel.UpdateAssetSizeText` where `1` was treated as a literal character instead of one decimal place (`0.0` with `InvariantCulture`, e.g., `63.5h` instead of `641h`, `9.4h` instead of `91h`).
- **Offline Playtime Totals (`SteamLibraryScanner`):** Sums `Playtime + PlaytimeDisconnected` (and respects `Playtime2wks`) from `localconfig.vdf` so offline session minutes are no longer missing.
- **Multi-Account Playtime Isolation:** When Steam is closed (`ActiveUserId == 0`), resolves the single most recent local account via `config/loginusers.vdf` (`MostRecent` / `Timestamp` / `AutoLogin`)—or the single latest `localconfig.vdf` fallback—instead of merging other accounts' playtimes.
- **Uncached Playtime Honesty:** Displays `—` with an explanatory tooltip instead of a misleading `0h` when Steam records a `LastPlayed` date without cached local playtime in `localconfig.vdf`.

### Added
- **Side-by-Side Idler App Picker, Presets & Custom Auto-Stop:** Browse, filter (`Games` / `Installed` / `Favorites` / `All`), search (`Ctrl+F`), and multi-select up to Steam's 32-app cap directly inside the **Idler** tab (`Start Selected (N)`), set custom auto-stop minutes (`0–1440`), and save/launch/delete 1-click **Saved Presets** (e.g., *Card Farm*).
- **Favorites / Pin & Hide Apps:** Pin favorite games to the top of Library and Idler views with ★ buttons or right-click context menus, filter by `★ Favorites` or `Hidden`, hide clutter locally, and restore all with **Unhide All**.
- **Achievement & Stat Backup / Restore (JSON):** Export any game's achievements and numeric stats to an indented local JSON snapshot (**Backup**), and **Restore** snapshots cleanly into pending review (enforcing AppID matching, protected items, and stat schema bounds before you click **Commit Changes**).
- **Timed / Drip Achievement Unlocker:** Unlock `Pending`, `Filtered Locked`, or `All Locked` achievements gradually with configurable min/max randomized delays (`1–3600s`), optional queue shuffle, live countdown/progress banner with **Pause/Resume/Cancel**, and automatic pause if Steam disconnects or a game starts.
- **Compact Settings Drawer (`⚙`):** Live switch between 5 frozen-brush accent presets (`Indigo`, `Emerald`, `Sky`, `Violet`, `Amber`), toggle **Low-RAM / Lite Mode** (shrinks LRU image cache to `64`/`96` entries at `220px`/`48px`, caps prefetch, and collapses secondary list/idler thumbnails), configure window close/tray behavior (`Smart`, `Always minimize`, `Always exit`), clear image memory & disk caches, and manage updates.

### Improved
- **Modern Minimal Dark UI & Low-Spec PC Optimization:** Segmented top navigation pill, deeper obsidian surface contrast, right-click dark context menus, `Linear` bitmap scaling on pre-decoded artwork, `VirtualizingPanel.CacheLength="1"` (`CacheLengthUnit="Page"`), `HasDropShadow="False"` tooltips/menus, and 120ms debounced search inputs.
- **Test Coverage:** Expanded automated suite from 41 to 79 unit & integration tests, adding headless WPF XAML resource/layout instantiation across all 5 accent themes alongside playtime, backup/restore, drip unlocker, settings migration, and ViewModel feature tests.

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

[0.9.0]: https://github.com/efeartn/Tally/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/efeartn/Tally/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/efeartn/Tally/compare/v0.6.1...v0.7.0
[0.6.1]: https://github.com/efeartn/Tally/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/efeartn/Tally/compare/v0.5.2...v0.6.0
[0.5.2]: https://github.com/efeartn/Tally/compare/v0.5.1...v0.5.2
[0.5.1]: https://github.com/efeartn/Tally/compare/v0.5.0...v0.5.1
[0.5.0]: https://github.com/efeartn/Tally/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/efeartn/Tally/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/efeartn/Tally/compare/v0.2.1...v0.3.0
[0.2.1]: https://github.com/efeartn/Tally/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/efeartn/Tally/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/efeartn/Tally/releases/tag/v0.1.0
