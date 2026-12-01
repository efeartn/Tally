# Contributing to Tally

Thank you for contributing to **Tally**! All contributions are licensed under the **GNU General Public License v3.0** ([LICENSE](LICENSE)).

## Development Environment

1. **Windows 10 / 11 (x64)** with **.NET 8 SDK** (`8.0.x`).
2. **Python 3.10+** with **Pillow** (`pip install pillow`) if you modify `scripts/generate_icons.py` and need to regenerate `assets/tally.*`.
3. Verify everything builds and passes locally before submitting a PR:

```powershell
dotnet restore Tally.sln
dotnet build Tally.sln -c Release --no-restore
dotnet test Tally.sln -c Release --no-build --verbosity normal
```

## Architecture Guidelines

- **Keep `Tally.Core` Platform-Agnostic:** Do not introduce Windows Registry calls, Win32 P/Invoke, WinForms, or WPF dependencies into `src/Tally.Core`.
- **Isolate OS Integrations:** Place all Windows-specific interop inside `src/Tally.App/Platform/Windows/` behind the interfaces in `src/Tally.Core/Abstractions/`.
- **Never Commit Proprietary Binaries:** Do not commit `steamclient64.dll`, `steamclient.dll`, `steam_api*.dll`, or real user `.vdf`/`.acf`/`.bin` cache files. Construct synthetic fixtures in tests or temp directories.
- **Keep Tests Headless CI-Safe:** Every test in `src/Tally.Tests` must run reliably on `windows-latest` GitHub Actions runners without Steam installed.

## Commit Conventions

Use clean [Conventional Commits](https://www.conventionalcommits.org/):
- `feat(core): ...`, `feat(windows): ...`, `feat(ui): ...`
- `fix(...): ...`
- `test: ...`
- `docs: ...`
- `ci: ...`
- `chore: ...`
