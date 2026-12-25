using System.Diagnostics;

namespace Leigod_Auto_Pause.Installer;

public enum SdkPatchStatus
{
    Applied,
    AlreadyApplied,
    PatternNotFound,
    PatternAmbiguous
}

public static class SdkVerifyPatch
{
    // CLogicHelper::VerifyAppAsar:
    //   cmp dword ptr [eax + 0x2c8], 1   ; verify_app_asar config flag
    //   je  <verify>                     ; jump to remote XML app.asar MD5 check
    //   ... "no need verify app_asar" -> return
    // Patching `74 rel8` to `90 90` always takes LeiGod's built-in "no need verify app_asar" return path.
    private static readonly byte[] UnpatchedPattern =
        [0x83, 0xB8, 0xC8, 0x02, 0x00, 0x00, 0x01, 0x74];

    private static readonly byte[] PatchedPattern =
        [0x83, 0xB8, 0xC8, 0x02, 0x00, 0x00, 0x01, 0x90];

    public static SdkPatchStatus TryPatchBytes(byte[] source, out byte[] result)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        result = source;
        var unpatchedCount = CountOccurrences(source, UnpatchedPattern);
        if (unpatchedCount == 1)
        {
            int idx = IndexOfPattern(source, UnpatchedPattern, 0);
            var patched = (byte[])source.Clone();
            patched[idx + 7] = 0x90;
            patched[idx + 8] = 0x90;
            result = patched;
            return SdkPatchStatus.Applied;
        }

        var patchedCount = CountOccurrences(source, PatchedPattern);
        if (unpatchedCount == 0 && patchedCount == 1)
        {
            return SdkPatchStatus.AlreadyApplied;
        }

        return unpatchedCount > 1 ? SdkPatchStatus.PatternAmbiguous : SdkPatchStatus.PatternNotFound;
    }

    public static bool IsPatchedBytes(byte[] source)
    {
        return CountOccurrences(source, UnpatchedPattern) == 0
            && CountOccurrences(source, PatchedPattern) == 1;
    }

    public static string GetSdkExePath(string installDirectory)
    {
        return Path.Combine(installDirectory, "resources", "leishenSdk", "leishenSdk.exe");
    }

    public static bool EnsurePatchedForInstall(string installDirectory, Action<string>? log = null)
    {
        var logWrite = log ?? (_ => { });
        var sdkExePath = GetSdkExePath(installDirectory);
        if (!File.Exists(sdkExePath))
        {
            logWrite($"leishenSdk.exe not found at {sdkExePath}");
            return false;
        }

        var currentBytes = File.ReadAllBytes(sdkExePath);
        var initialStatus = TryPatchBytes(currentBytes, out var patchedBytes);
        if (initialStatus == SdkPatchStatus.AlreadyApplied)
        {
            logWrite("SDK verify_app_asar skip is already applied.");
            return true;
        }

        if (initialStatus != SdkPatchStatus.Applied)
        {
            logWrite($"SDK verify_app_asar pattern check failed: {initialStatus}.");
            return false;
        }

        var closer = new LeigodProcessCloser();
        closer.CloseProcessesForInstallDirectory(installDirectory);
        CloseSdkProcesses(installDirectory);

        var backupPath = sdkExePath + ".autopause-bak";
        if (!File.Exists(backupPath))
        {
            File.WriteAllBytes(backupPath, currentBytes);
            logWrite($"Saved initial leishenSdk.exe backup to {backupPath}.");
        }

        for (var attempt = 1; attempt <= 8; attempt++)
        {
            try
            {
                File.WriteAllBytes(sdkExePath, patchedBytes);
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                closer.CloseProcessesForInstallDirectory(installDirectory);
                CloseSdkProcesses(installDirectory);
                if (attempt == 8)
                {
                    logWrite($"Writing patched leishenSdk.exe failed: {ex.Message}");
                    return false;
                }
                Thread.Sleep(300);
            }
        }

        var verifyBytes = File.ReadAllBytes(sdkExePath);
        if (!IsPatchedBytes(verifyBytes))
        {
            logWrite("Patched leishenSdk.exe verification failed.");
            return false;
        }

        logWrite("SDK verify_app_asar skip patch applied and verified.");
        return true;
    }

    private static void CloseSdkProcesses(string installDirectory)
    {
        foreach (var process in Process.GetProcessesByName("leishenSdk"))
        {
            using (process)
            {
                try
                {
                    string? path = null;
                    try { path = process.MainModule?.FileName; } catch { }
                    if (path is null)
                    {
                        path = Path.Combine(installDirectory, "resources", "leishenSdk", "leishenSdk.exe");
                    }

                    if (!LeigodProcessCloser.IsProcessInInstallDirectory(path, installDirectory))
                    {
                        continue;
                    }

                    if (!process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                }
                catch
                {
                    // Best effort before retrying write.
                }
            }
        }
    }

    private static int CountOccurrences(byte[] source, byte[] pattern)
    {
        var count = 0;
        var offset = 0;
        while (offset <= source.Length - pattern.Length)
        {
            var idx = IndexOfPattern(source, pattern, offset);
            if (idx < 0)
            {
                break;
            }
            count++;
            offset = idx + 1;
        }
        return count;
    }

    private static int IndexOfPattern(byte[] source, byte[] pattern, int startIndex)
    {
        for (int i = startIndex; i <= source.Length - pattern.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (source[i + j] != pattern[j])
                {
                    match = false;
                    break;
                }
            }
            if (match)
            {
                return i;
            }
        }
        return -1;
    }
}
