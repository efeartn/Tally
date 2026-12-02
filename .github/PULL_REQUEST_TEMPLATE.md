## Summary

<!-- Briefly describe what this PR changes and why. -->

## Type of Change

- [ ] Bug fix
- [ ] Feature / UX improvement
- [ ] Performance / memory optimization
- [ ] Documentation / CI / packaging

## Verification Checklist

- [ ] `dotnet build Tally.sln -c Release --no-restore` succeeds cleanly with **0 warnings** and **0 errors**.
- [ ] `dotnet test Tally.sln -c Release --no-build --verbosity normal` passes all tests.
- [ ] Windows-specific APIs stay inside `src/Tally.App/Platform/Windows/` (`Tally.Core` stays cross-platform).
- [ ] Zero proprietary Valve binaries (`steamclient*.dll`), secrets, or user cache files are committed.
