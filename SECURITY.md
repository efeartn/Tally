# Security Policy

## Security Posture

**Tally** is designed from the ground up with strict local isolation and zero-trust defaults:

- **Pure Local & Zero-Login:** Tally never asks for, reads, transmits, or stores Steam passwords, 2FA codes, session cookies, or Steam Web API keys.
- **Zero Bundled Proprietary Binaries:** No Valve executables or DLLs (`steamclient64.dll`, `steamclient.dll`, etc.) are bundled or committed. Tally dynamically locates and loads the user's already-installed Steam client library at runtime.
- **Isolated Process Execution:** Every game worker runs in a dedicated `--worker <AppID>` child process assigned to a Windows Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`), terminating immediately if the parent process exits or crashes.
- **Verified Auto-Updater:** In-app update checks enforce `https://` download and checksum URLs and strictly verify `SHA-256` against `SHA256SUMS.txt` before launching the Setup installer or performing an atomic `File.Replace` self-swap (with UTF-8 BOM, parameterized PowerShell arguments to prevent path/quote injection).
- **Local Artwork Validation:** Downloaded Steam CDN cover art and achievement icons are magic-byte verified (JPEG, PNG, GIF, or WebP) before persisting under `%LocalAppData%\Tally\cache`.

## Supported Versions

Security fixes are released for the latest `0.x` minor release only.

| Version | Supported |
| --- | --- |
| `0.2.x` | Yes |
| `< 0.2.0` | No — please update to the latest release |

## Reporting a Vulnerability

If you discover a security vulnerability (for example, in IPC/RPC handling, path sanitization, updater verification, or process isolation), please **do not disclose it publicly right away**:

1. Open a **Private Security Advisory** on GitHub via the **Security → Advisories → Report a vulnerability** tab at `https://github.com/efeartn/Tally/security/advisories/new`.
2. If private advisories are unavailable for your account, open an issue without exploit details requesting a private contact channel at `https://github.com/efeartn/Tally/issues`.

Please include steps to reproduce, affected version/install mode (Setup vs. Portable), and potential impact. We aim to acknowledge reports within 48 hours and release verified patches via GitHub Releases with updated `SHA256SUMS.txt` checksums.
