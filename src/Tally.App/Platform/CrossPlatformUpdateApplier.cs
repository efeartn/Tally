using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Tally.Core.Updates;

namespace Tally.App.Platform;

/// <summary>
/// Applies verified Tally update packages cleanly on Windows (Setup / Portable atomic File.Replace),
/// macOS (mount DMG in Finder), and Linux (AppImage atomic replacement / portable tar.gz swap).
/// </summary>
public sealed class CrossPlatformUpdateApplier : IUpdateApplier
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public bool LaunchUpdateAndPrepareExit(string verifiedPackagePath, TallyInstallKind installKind)
    {
        if (string.IsNullOrWhiteSpace(verifiedPackagePath) || !File.Exists(verifiedPackagePath))
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            return ApplyWindowsUpdate(verifiedPackagePath, installKind);
        }

        if (OperatingSystem.IsMacOS())
        {
            return ApplyMacUpdate(verifiedPackagePath);
        }

        if (OperatingSystem.IsLinux())
        {
            return ApplyLinuxUpdate(verifiedPackagePath, installKind);
        }

        return false;
    }

    private static bool ApplyWindowsUpdate(string verifiedPackagePath, TallyInstallKind installKind)
    {
        if (installKind == TallyInstallKind.Setup)
        {
            using var setupProc = Process.Start(new ProcessStartInfo
            {
                FileName = verifiedPackagePath,
                Arguments = "/CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
                UseShellExecute = true,
            });
            return setupProc is not null;
        }

        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) ||
            !File.Exists(currentExe) ||
            string.Equals(Path.GetFileName(currentExe), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string scriptDir = Path.GetDirectoryName(verifiedPackagePath) ?? Path.GetTempPath();
        string scriptPath = Path.Combine(scriptDir, "apply-portable-update.ps1");

        const string script = """
            param(
                [Parameter(Mandatory = $true)][int]$TargetPid,
                [Parameter(Mandatory = $true)][string]$Src,
                [Parameter(Mandatory = $true)][string]$Dst
            )

            $ErrorActionPreference = 'Stop'
            $staged = "$Dst.update.tmp"
            $backup = "$Dst.update.bak"

            for ($i = 0; $i -lt 50; $i++) {
                if (-not (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 300
            }

            $swapped = $false
            for ($i = 0; $i -lt 20; $i++) {
                try {
                    Copy-Item -LiteralPath $Src -Destination $staged -Force
                    [System.IO.File]::Replace($staged, $Dst, $backup, $true)
                    Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue
                    $swapped = $true
                    break
                } catch {
                    Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue
                    Start-Sleep -Milliseconds 300
                }
            }

            if ($swapped) {
                Remove-Item -LiteralPath $Src -Force -ErrorAction SilentlyContinue
                Start-Process -FilePath $Dst
            }
            Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
            """;

        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        string powerShellExe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var psi = new ProcessStartInfo
        {
            FileName = powerShellExe,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-WindowStyle");
        psi.ArgumentList.Add("Hidden");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(scriptPath);
        psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add(verifiedPackagePath);
        psi.ArgumentList.Add(currentExe);

        using var proc = Process.Start(psi);
        return proc is not null;
    }

    private static bool ApplyMacUpdate(string verifiedPackagePath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "open",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add(verifiedPackagePath);
        using var proc = Process.Start(psi);
        return proc is not null;
    }

    private static bool ApplyLinuxUpdate(string verifiedPackagePath, TallyInstallKind installKind)
    {
        string scriptDir = Path.GetDirectoryName(verifiedPackagePath) ?? Path.GetTempPath();
        string pidArg = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

        if (installKind == TallyInstallKind.AppImage)
        {
            string? appImagePath = Environment.GetEnvironmentVariable("APPIMAGE");
            if (string.IsNullOrWhiteSpace(appImagePath) || !File.Exists(appImagePath))
            {
                return OpenDirectoryFallback(scriptDir);
            }

            string? appImageDir = Path.GetDirectoryName(appImagePath);
            if (!IsDirectoryWritable(appImageDir))
            {
                _ = OpenDirectoryFallback(scriptDir);
                return false;
            }

            string scriptPath = Path.Combine(scriptDir, "apply-appimage-update.sh");
            const string script = """
                #!/bin/sh
                set -eu
                TARGET_PID="$1"
                SRC="$2"
                DST="$3"

                i=0
                while [ "$i" -lt 50 ]; do
                  if ! kill -0 "$TARGET_PID" 2>/dev/null; then
                    break
                  fi
                  sleep 0.3
                  i=$((i + 1))
                done

                STAGED="${DST}.update.tmp"
                cp -f "$SRC" "$STAGED"
                chmod +x "$STAGED"
                mv -f "$STAGED" "$DST"
                rm -f "$SRC" "$0"
                nohup "$DST" >/dev/null 2>&1 &
                """;

            return RunPosixUpdateScript(scriptPath, script, pidArg, verifiedPackagePath, appImagePath);
        }

        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) ||
            !File.Exists(currentExe) ||
            string.Equals(Path.GetFileNameWithoutExtension(currentExe), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string? exeDir = Path.GetDirectoryName(currentExe);
        if (!IsDirectoryWritable(exeDir) || !verifiedPackagePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
        {
            _ = OpenDirectoryFallback(scriptDir);
            return false;
        }

        string tarScriptPath = Path.Combine(scriptDir, "apply-linux-update.sh");
        const string tarScript = """
            #!/bin/sh
            set -eu
            TARGET_PID="$1"
            ARCHIVE="$2"
            DST="$3"

            i=0
            while [ "$i" -lt 50 ]; do
              if ! kill -0 "$TARGET_PID" 2>/dev/null; then
                break
              fi
              sleep 0.3
              i=$((i + 1))
            done

            TMPDIR="$(mktemp -d)"
            cleanup() {
              rm -rf "$TMPDIR"
            }
            trap cleanup EXIT

            tar -xzf "$ARCHIVE" -C "$TMPDIR"
            NEW_BIN=""
            if [ -f "$TMPDIR/Tally" ]; then
              NEW_BIN="$TMPDIR/Tally"
            else
              NEW_BIN="$(find "$TMPDIR" -maxdepth 2 -type f -name 'Tally' | head -n 1 || true)"
            fi

            if [ -n "$NEW_BIN" ] && [ -f "$NEW_BIN" ]; then
              STAGED="${DST}.update.tmp"
              cp -f "$NEW_BIN" "$STAGED"
              chmod +x "$STAGED"
              mv -f "$STAGED" "$DST"
              rm -f "$ARCHIVE" "$0"
              nohup "$DST" >/dev/null 2>&1 &
            fi
            """;

        return RunPosixUpdateScript(tarScriptPath, tarScript, pidArg, verifiedPackagePath, currentExe);
    }

    private static bool RunPosixUpdateScript(string scriptPath, string content, string pidArg, string src, string dst)
    {
        File.WriteAllText(scriptPath, content.Replace("\r\n", "\n", StringComparison.Ordinal), Utf8NoBom);
        var psi = new ProcessStartInfo
        {
            FileName = "/bin/sh",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add(scriptPath);
        psi.ArgumentList.Add(pidArg);
        psi.ArgumentList.Add(src);
        psi.ArgumentList.Add(dst);

        using var proc = Process.Start(psi);
        return proc is not null;
    }

    private static bool IsDirectoryWritable(string? directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return false;
        }

        string probe = Path.Combine(directoryPath, $".tally-write-test-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool OpenDirectoryFallback(string dir)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "xdg-open",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add(dir);
            using var _ = Process.Start(psi);
            return false;
        }
        catch
        {
            return false;
        }
    }
}
