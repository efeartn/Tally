using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Tally.Core.Updates;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Applies a verified Tally update package for either Setup (Inno Setup installer) or Portable (atomic Win32 File.Replace).
/// </summary>
public sealed class WindowsUpdateApplier : IUpdateApplier
{
    public bool LaunchUpdateAndPrepareExit(string verifiedPackagePath, TallyInstallKind installKind)
    {
        if (string.IsNullOrWhiteSpace(verifiedPackagePath) || !File.Exists(verifiedPackagePath))
        {
            return false;
        }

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

        // Fixed parameterized script — zero string interpolation of file paths, avoiding quoting/Unicode injection.
        // Written with UTF-8 BOM so Windows PowerShell 5.1 always decodes Unicode cleanly regardless of ANSI codepage.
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
}
