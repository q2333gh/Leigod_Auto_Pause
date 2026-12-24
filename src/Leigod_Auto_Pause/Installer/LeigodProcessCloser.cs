using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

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

        for (var attempt = 0; attempt < 8; attempt++)
        {
            closedCount += CloseMatchingProcesses(normalizedInstallDirectory);
            if (!HasMatchingProcesses(normalizedInstallDirectory))
            {
                break;
            }

            Thread.Sleep(250);
        }

        return closedCount;
    }

    private bool ShouldCloseProcess(Process process, string normalizedInstallDirectory)
    {
        var processPath = _getProcessPath(process);
        if (string.IsNullOrWhiteSpace(processPath))
        {
            // LeiGod helper processes sometimes hide their image path. The process
            // name filter is already specific, so still close them.
            return true;
        }

        return IsProcessInInstallDirectory(processPath, normalizedInstallDirectory);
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

    private int CloseMatchingProcesses(string normalizedInstallDirectory)
    {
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

                    if (!ShouldCloseProcess(process, normalizedInstallDirectory))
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

    private bool HasMatchingProcesses(string normalizedInstallDirectory)
    {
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

                    if (ShouldCloseProcess(process, normalizedInstallDirectory))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static string? TryGetProcessPath(Process process)
    {
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            if (QueryFullProcessImageName(process.Handle, 0, buffer, ref size))
            {
                return buffer.ToString();
            }
        }
        catch
        {
            // Fall back to MainModule when the native query is unavailable.
        }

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

            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
            return process.HasExited;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(
        IntPtr hProcess,
        int dwFlags,
        StringBuilder lpExeName,
        ref int lpdwSize);
}
