using System.Diagnostics;

namespace Leigod_Auto_Pause.Installer;

public sealed class LeigodProcessCloser
{
    private static readonly string[] ProcessNames = ["leigod", "leigod_launcher"];

    private readonly Func<string, Process[]> _getProcessesByName;
    private readonly Func<Process, string?> _getProcessPath;
    private readonly Func<Process, bool> _closeProcess;

    public LeigodProcessCloser(
        Func<string, Process[]>? getProcessesByName = null,
        Func<Process, string?>? getProcessPath = null,
        Func<Process, bool>? closeProcess = null)
    {
        _getProcessesByName = getProcessesByName ?? Process.GetProcessesByName;
        _getProcessPath = getProcessPath ?? TryGetProcessPath;
        _closeProcess = closeProcess ?? TryCloseProcess;
    }

    public int CloseProcessesForInstallDirectory(string installDirectory)
    {
        var normalizedInstallDirectory = InstallDirectorySafety.NormalizeDirectoryPath(installDirectory);
        var closedCount = 0;

        foreach (var processName in ProcessNames)
        {
            Process[] processes;
            try
            {
                processes = _getProcessesByName(processName);
            }
            catch
            {
                continue;
            }

            foreach (var process in processes)
            {
                using (process)
                {
                    if (process.Id == Environment.ProcessId)
                    {
                        continue;
                    }

                    var processPath = _getProcessPath(process);
                    if (!IsProcessInInstallDirectory(processPath, normalizedInstallDirectory))
                    {
                        continue;
                    }

                    if (_closeProcess(process))
                    {
                        closedCount++;
                    }
                }
            }
        }

        return closedCount;
    }

    public static bool IsProcessInInstallDirectory(string? processPath, string installDirectory)
    {
        if (string.IsNullOrWhiteSpace(processPath) || string.IsNullOrWhiteSpace(installDirectory))
        {
            return false;
        }

        string processDirectory;
        try
        {
            processDirectory = InstallDirectorySafety.NormalizeDirectoryPath(Path.GetDirectoryName(processPath) ?? string.Empty);
        }
        catch
        {
            return false;
        }

        var normalizedInstallDirectory = InstallDirectorySafety.NormalizeDirectoryPath(installDirectory);
        if (string.Equals(processDirectory, normalizedInstallDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = normalizedInstallDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return processDirectory.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryGetProcessPath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryCloseProcess(Process process)
    {
        try
        {
            if (process.HasExited)
            {
                return false;
            }

            if (process.CloseMainWindow() && process.WaitForExit(3000))
            {
                return true;
            }

            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
            return process.HasExited;
        }
        catch
        {
            return false;
        }
    }
}
