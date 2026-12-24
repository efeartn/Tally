# Contributing to Tally

Thank you for helping improve **Tally**! Every contribution must preserve Tally's core principles: **GNU GPLv3 FOSS**, **pure-local zero-login operation**, **low CPU/RAM overhead**, and **zero bundled proprietary Valve binaries**.

---

## Prerequisites

- **Windows, macOS, or Linux**
- **.NET 8 SDK** (`8.0.x`)
- **Steam desktop client** for manual runtime checks only. Automated tests use temporary local libraries, fake workers, and stub HTTP handlers.
- **Inno Setup 6** *(optional on Windows, only needed to compile `Tally-Setup-win-x64.exe`)*

---

## Building & Testing Locally

```powershell
# Restore packages
dotnet restore Tally.sln

# Build Release (must compile cleanly with 0 warnings)
dotnet build Tally.sln -c Release --no-restore

# Run all unit & integration tests
dotnet test Tally.sln -c Release --no-build --verbosity normal
```

---

For website changes, run `node --test scripts/site.test.mjs` with Node.js 18 or later. The checks compare downloads with the release workflow and check local assets.

## Architecture & Coding Rules

1. **Keep `Tally.Core` Cross-Platform:** Never reference Win32 P/Invoke, `Microsoft.Win32`, WPF, or WinForms inside `src/Tally.Core/`. Keep OS-specific implementations strictly inside `src/Tally.App/Platform/Windows/` behind interfaces defined in `src/Tally.Core/Abstractions/PlatformAbstractions.cs`.
2. **Never Bundle Valve Binaries or Secrets:** Never commit `steamclient64.dll`, `steamclient.dll`, local `UserGameStatsSchema_*.bin` captures, VDF/ACF dumps containing user data, passwords, tokens, or API keys.
3. **Read-Only Live Testing:** When testing `steamclient64.dll` locally, stick to read-only `appId = 0` checks (`--resolve-apps`); never modify real user achievements/stats in automated tests.
4. **Performance Matters:** Avoid UI-thread polling, unbounded image caches, or `Process.GetProcesses()` sweeps; keep virtualized collections and `ConfigureAwait(false)` intact in background paths.

---

## Pull Request Checklist

- [ ] `dotnet build Tally.sln -c Release --no-restore` succeeds with **0 warnings** and **0 errors**.
- [ ] `dotnet test Tally.sln -c Release --no-build --verbosity normal` passes completely (new features/bug fixes include tests).
- [ ] No Valve DLLs, binaries, or personal Steam cache files are included in the diff.
- [ ] Code changes respect the GPL-3.0-or-later license and portability boundary (`Tally.Core` vs `Platform/Windows`).
