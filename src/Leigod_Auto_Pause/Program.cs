using System.Diagnostics;
using System.Security.Principal;
using AsarSharp;
using Leigod_Auto_Pause;
using Leigod_Auto_Pause.Installer;
using SettingManager;

class Program
{
    private const string TempPatchDirectoryPrefix = "AsarPatcher_";

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AllocConsole();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    public static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    // Plugin script is embedded in this executable so patching and startup never depend on Gitee.

    static async Task Main(string[] args)
    {
        PatchLog.Initialize();
        PatchLog.Write($"args={string.Join(' ', args)}");
        try
        {
            var bootstrapArgs = BootstrapArguments.Parse(args);
            PatchLog.Write($"installedLaunch={bootstrapArgs.IsInstalledLaunch}; noWait={bootstrapArgs.NoWait}; installDirectory={bootstrapArgs.InstallDirectory}");
            var currentExePath = Environment.ProcessPath ?? throw new InvalidOperationException("Unable to resolve the current executable path.");
            var currentDirectory = InstallDirectorySafety.NormalizeDirectoryPath(AppContext.BaseDirectory);

            if (bootstrapArgs.InstallDirectory is not null)
            {
                await HandleElevatedInstallAsync(currentExePath, bootstrapArgs.InstallDirectory);
                return;
            }

            if (!bootstrapArgs.IsInstalledLaunch)
            {
                var locator = new LeigodInstallLocator(new SystemRegistryReader());
                var candidate = locator.LocateBestCandidate();
                var bootstrap = new LaunchBootstrap();
                var decision = bootstrap.Decide(
                    currentExePath,
                    currentDirectory,
                    candidate is null ? [] : [candidate]);

                if (decision.Action == BootstrapAction.InstallAndRelaunch)
                {
                    await StartInstallFlowAsync(currentExePath, decision.TargetDirectory!);
                    return;
                }

                if (decision.Action == BootstrapAction.Abort)
                {
                    ShowError(decision.ErrorMessage ?? "LeiGod install directory was not found.", "Install failed");
                    return;
                }
            }

            if (!IsRunningAsAdmin())
            {
                RelaunchSelfWithArguments(args, runAsAdmin: true);
                return;
            }

            await RunPatchAndLaunchAsync(currentDirectory, bootstrapArgs.NoWait);
        }
        catch (Exception ex)
        {
            PatchLog.Write($"Fatal error: {ex}");
            ShowError($"Unexpected error:\n\n{ex.Message}", "Fatal error");
        }
    }

    private static async Task StartInstallFlowAsync(string sourceExePath, string installDirectory)
    {
        if (!InstallDirectorySafety.TryValidateInstallDirectory(installDirectory, null, out var normalizedInstallDirectory, out var errorMessage))
        {
            ShowError(errorMessage, "Install failed");
            return;
        }

        if (IsRunningAsAdmin())
        {
            await HandleElevatedInstallAsync(sourceExePath, normalizedInstallDirectory);
            return;
        }

        RelaunchSelfWithArguments([BootstrapArguments.PerformInstallFlag, normalizedInstallDirectory], runAsAdmin: true);
    }

    private static async Task HandleElevatedInstallAsync(string sourceExePath, string installDirectory)
    {
        if (!InstallDirectorySafety.TryValidateInstallDirectory(installDirectory, null, out var normalizedInstallDirectory, out var errorMessage))
        {
            ShowError(errorMessage, "Install failed");
            return;
        }

        if (!IsRunningAsAdmin())
        {
            RelaunchSelfWithArguments([BootstrapArguments.PerformInstallFlag, normalizedInstallDirectory], runAsAdmin: true);
            return;
        }

        var installer = new SelfInstaller();
        var desktopDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var installedExePath = installer.Install(sourceExePath, normalizedInstallDirectory, desktopDirectory);

        RelaunchExecutable(installedExePath, [BootstrapArguments.InstalledLaunchFlag], runAsAdmin: true);
        await Task.CompletedTask;
    }

    private static async Task RunPatchAndLaunchAsync(string currentDirectory, bool noWait)
    {
        if (!InstallDirectorySafety.TryValidateInstallDirectory(currentDirectory, null, out var normalizedCurrentDirectory, out var errorMessage))
        {
            PatchLog.Write($"Launch validation failed: {errorMessage}");
            ShowError(errorMessage, "Launch failed");
            return;
        }

        var asarPath = Path.Combine(normalizedCurrentDirectory, "resources", "app.asar");
        PatchLog.Write($"asarPath={asarPath}");
        EnsureExternalPluginConfigTemplate();

        if (await NeedUpdate(asarPath))
        {
            AllocConsole();
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            PatchLog.AttachConsole();
            Console.WriteLine("First run or update detected. Fetching the plugin.");
            var patchSuccess = await ApplyPatch(asarPath);
            if (patchSuccess)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("Starting LeiGod...");
                EnsureSdkVerifyPatchBeforeLaunch(normalizedCurrentDirectory);
                LaunchLeigod(normalizedCurrentDirectory);
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Patch failed. Press any key to exit.");
                Console.ResetColor();
                if (!noWait)
                {
                    Console.ReadKey();
                }
            }

            FreeConsole();
            return;
        }

        PatchLog.Write("No update needed. Starting LeiGod.");
        EnsureSdkVerifyPatchBeforeLaunch(normalizedCurrentDirectory);
        LaunchLeigod(normalizedCurrentDirectory);
    }

    private static void EnsureExternalPluginConfigTemplate()
    {
        try
        {
            var configPath = PluginRuntimeConfig.GetDefaultConfigPath();
            var existed = File.Exists(configPath);
            PluginRuntimeConfig.EnsureTemplate(configPath);
            PatchLog.Write(existed
                ? $"External plugin config path={configPath} (loaded by wrapper on start)."
                : $"Created default external plugin config at {configPath} (graceTimeoutMs=60000).");
        }
        catch (Exception ex)
        {
            PatchLog.Write($"External plugin config template skipped: {ex.Message}");
        }
    }

    private static void EnsureSdkVerifyPatchBeforeLaunch(string installDirectory)
    {
        try
        {
            var ok = SdkVerifyPatch.EnsurePatchedForInstall(installDirectory, msg => PatchLog.Write(msg));
            PatchLog.Write(ok
                ? "SDK verify_app_asar hook ready."
                : "SDK verify_app_asar hook not ready (asar MD5 guard may still close LeiGod).");
        }
        catch (Exception ex)
        {
            PatchLog.Write($"SDK verify_app_asar hook error: {ex.Message}");
        }
    }

    public static async Task<bool> ApplyPatch(string asarPath)
    {
        string? tempDir = null;
        string? patchedAsarPath = null;
        byte[]? originalMainJsBytes = null;
        byte[]? wrapperBytes = null;
        try
        {
            Console.WriteLine("Looking for app.asar...");
            Thread.Sleep(2000);
            if (!File.Exists(asarPath))
            {
                throw new FileNotFoundException("app.asar was not found. Make sure LeiGod is installed.");
            }

            Console.WriteLine("Found app.asar.");

            tempDir = Path.Combine(Path.GetTempPath(), TempPatchDirectoryPrefix + Path.GetRandomFileName());
            tempDir = ArchivePathSafety.EnsurePathWithinRoot(Path.GetTempPath(), tempDir);
            Directory.CreateDirectory(tempDir);
            Console.WriteLine("Extracting app.asar...");

            using (var extractor = new AsarExtractor(asarPath, tempDir))
            {
                extractor.Extract();
            }

            Console.WriteLine("Extraction finished.");
            Console.WriteLine("Using embedded plugin script (offline, no Gitee access).");

            byte[] fileBytes = PluginScriptAssets.LoadUpstreamPluginBytes();
            wrapperBytes = PluginScriptAssets.LoadWrapperScriptBytes();
            originalMainJsBytes = PluginAsarLayout.Apply(tempDir, fileBytes, wrapperBytes);
            Console.WriteLine($"Plugin script written to {PluginAsarLayout.UpstreamPluginRelativePath} and wrapper to {PluginAsarLayout.PluginEntryRelativePath}.");
            Console.WriteLine("Original dist/main/main.js loader preserved and package.json entry updated.");

            var backupAsarPath = asarPath + ".bak";
            if (!File.Exists(backupAsarPath))
            {
                File.Copy(asarPath, backupAsarPath, true);
                Console.WriteLine("Backing up the original app.asar...");
            }

            patchedAsarPath = ArchivePathSafety.EnsurePathWithinRoot(Path.GetTempPath(), tempDir + ".asar");
            Console.WriteLine("Repacking app.asar...");
            using (var archiver = new AsarArchiver(tempDir, patchedAsarPath))
            {
                archiver.Archive();
            }

            Console.WriteLine("Repack finished.");
            Console.WriteLine("Closing LeiGod processes that are using app.asar...");
            var installDirectory = Path.GetDirectoryName(Path.GetDirectoryName(asarPath)!)
                ?? throw new InvalidOperationException("Unable to resolve the LeiGod install directory from the app.asar path.");
            ReplacePatchedAsar(installDirectory, patchedAsarPath, asarPath);
            Console.WriteLine("Overwrite succeeded.");
            Console.WriteLine("Verifying the patched app.asar...");
            await VerifyPatchedAsarAsync(asarPath, fileBytes, wrapperBytes!, originalMainJsBytes!);
            Console.WriteLine("Updating patch state...");
            Thread.Sleep(2000);

            var newAsarHash = GetFileSha256(asarPath);
            var newJsHash = GetBytesSha256(fileBytes);
            Manager.Save(new AppSettings
            {
                PatchedAsarHash = newAsarHash,
                AppliedJsHash = newJsHash,
                PatchLayoutVersion = PluginAsarLayout.PatchLayoutVersion
            });
            Console.WriteLine("Patch state updated.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Patch failed: {ex.Message}");
            return false;
        }
        finally
        {
            TryDeleteSafeTempDirectory(tempDir);
            TryDeleteSafeTempFile(patchedAsarPath);
        }

        return true;
    }

    public static Task<bool> NeedUpdate(string asarPath)
    {
        var settings = Manager.Load();
        if (settings is null || string.IsNullOrEmpty(settings.PatchedAsarHash))
        {
            PatchLog.Write("NeedUpdate=true because no previous patch state was found.");
            return Task.FromResult(true);
        }

        if (settings.PatchLayoutVersion < PluginAsarLayout.PatchLayoutVersion)
        {
            PatchLog.Write($"NeedUpdate=true because patch layout version changed. current={settings.PatchLayoutVersion}; required={PluginAsarLayout.PatchLayoutVersion}");
            return Task.FromResult(true);
        }

        var currentAsarHash = GetFileSha256(asarPath);
        if (!string.Equals(currentAsarHash, settings.PatchedAsarHash, StringComparison.OrdinalIgnoreCase))
        {
            PatchLog.Write($"NeedUpdate=true because app.asar hash changed. current={currentAsarHash}; saved={settings.PatchedAsarHash}");
            return Task.FromResult(true);
        }

        // Compare against the embedded plugin script instead of fetching Gitee over network.
        var embeddedJsHash = GetBytesSha256(PluginScriptAssets.LoadUpstreamPluginBytes());
        var needsUpdate = !string.Equals(embeddedJsHash, settings.AppliedJsHash, StringComparison.OrdinalIgnoreCase);
        PatchLog.Write($"NeedUpdate={needsUpdate}; embeddedJs={embeddedJsHash}; savedJs={settings.AppliedJsHash} (offline check, no Gitee)");
        return Task.FromResult(needsUpdate);
    }

    public static string GetFileSha256(string filePath)
    {
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        using var stream = File.OpenRead(filePath);
        var hashBytes = sha256.ComputeHash(stream);
        return BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
    }

    public static string GetBytesSha256(byte[] data)
    {
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var hashBytes = sha256.ComputeHash(data);
        return BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
    }

    public static bool IsRunningAsAdmin()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static void LaunchLeigod(string resourcesPath)
    {
        try
        {
            var leigodExePath = Path.Combine(resourcesPath, "leigod_launcher.exe");
            if (Path.Exists(leigodExePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = leigodExePath,
                    UseShellExecute = true,
                });
            }
            else
            {
                ShowError("LeiGod launcher was not found. Check that the install directory is complete.", "Launch failed");
            }
        }
        catch (Exception ex)
        {
            ShowError($"Failed to start LeiGod:\n\n{ex.Message}", "Fatal error");
        }
    }

    private static void RelaunchSelfWithArguments(IReadOnlyList<string> args, bool runAsAdmin)
    {
        var currentExePath = Environment.ProcessPath ?? throw new InvalidOperationException("Unable to resolve the current executable path.");
        RelaunchExecutable(currentExePath, args, runAsAdmin);
    }

    private static void RelaunchExecutable(string executablePath, IReadOnlyList<string> args, bool runAsAdmin)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            Arguments = JoinArguments(args),
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory
        };

        if (runAsAdmin)
        {
            startInfo.Verb = "runas";
        }

        Process.Start(startInfo);
    }

    private static string JoinArguments(IReadOnlyList<string> args)
    {
        return string.Join(" ", args.Select(QuoteArgument));
    }

    private static string QuoteArgument(string arg)
    {
        if (string.IsNullOrEmpty(arg))
        {
            return "\"\"";
        }

        if (!arg.Contains(' ') && !arg.Contains('"'))
        {
            return arg;
        }

        return $"\"{arg.Replace("\"", "\\\"")}\"";
    }

    private static void TryDeleteSafeTempFile(string? tempFile)
    {
        if (string.IsNullOrWhiteSpace(tempFile) || !File.Exists(tempFile))
        {
            return;
        }

        try
        {
            var validatedTempFile = ArchivePathSafety.EnsurePathWithinRoot(Path.GetTempPath(), tempFile);
            var fileName = Path.GetFileName(validatedTempFile);
            if (!fileName.StartsWith(TempPatchDirectoryPrefix, StringComparison.Ordinal) ||
                !fileName.EndsWith(".asar", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"Skipped cleanup of unexpected temp file: {validatedTempFile}");
                return;
            }

            File.Delete(validatedTempFile);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Skipped unsafe temp file cleanup: {ex.Message}");
        }
    }

    private static void TryDeleteSafeTempDirectory(string? tempDir)
    {
        if (string.IsNullOrWhiteSpace(tempDir) || !Directory.Exists(tempDir))
        {
            return;
        }

        try
        {
            var validatedTempDirectory = ArchivePathSafety.EnsurePathWithinRoot(Path.GetTempPath(), tempDir);
            var directoryName = Path.GetFileName(validatedTempDirectory);
            if (!directoryName.StartsWith(TempPatchDirectoryPrefix, StringComparison.Ordinal))
            {
                Console.WriteLine($"Skipped cleanup of unexpected temp directory: {validatedTempDirectory}");
                return;
            }

            Directory.Delete(validatedTempDirectory, true);
            Console.WriteLine("Cleaned temp directory.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Skipped unsafe temp directory cleanup: {ex.Message}");
        }
    }

    private static void ReplacePatchedAsar(string installDirectory, string patchedAsarPath, string asarPath)
    {
        var closer = new LeigodProcessCloser();
        Exception? lastError = null;

        for (var attempt = 1; attempt <= 8; attempt++)
        {
            var closedCount = closer.CloseProcessesForInstallDirectory(installDirectory);
            if (closedCount > 0)
            {
                Console.WriteLine($"Closed {closedCount} LeiGod process(es).");
            }

            try
            {
                Console.WriteLine("Overwriting app.asar...");
                AsarFileAccess.ReplaceFile(patchedAsarPath, asarPath, retryCount: 8);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                Console.WriteLine($"app.asar is still in use. Retrying ({attempt}/8)...");
                Thread.Sleep(300);
            }
        }

        throw new IOException(
            lastError?.Message ?? "Unable to overwrite app.asar because it is still in use.",
            lastError);
    }

    private static async Task VerifyPatchedAsarAsync(string asarPath, byte[] expectedPluginBytes, byte[] expectedWrapperBytes, byte[] expectedMainJsBytes)
    {
        if (!File.Exists(asarPath))
        {
            throw new FileNotFoundException("Patched app.asar is missing, so the overwrite could not be verified.", asarPath);
        }

        string? verificationDir = null;
        try
        {
            verificationDir = Path.Combine(Path.GetTempPath(), TempPatchDirectoryPrefix + "Verify_" + Path.GetRandomFileName());
            verificationDir = ArchivePathSafety.EnsurePathWithinRoot(Path.GetTempPath(), verificationDir);
            Directory.CreateDirectory(verificationDir);

            using (var extractor = new AsarExtractor(asarPath, verificationDir))
            {
                extractor.Extract();
            }

            await Task.Run(() => PluginAsarLayout.Verify(verificationDir, expectedPluginBytes, expectedWrapperBytes, expectedMainJsBytes));
            Console.WriteLine("Overwrite verification succeeded.");
        }
        finally
        {
            TryDeleteSafeTempDirectory(verificationDir);
        }
    }

    private static void ShowError(string message, string caption)
    {
        PatchLog.Write($"{caption}: {message}");
        MessageBox(IntPtr.Zero, message, caption, 0x10);
    }
}
