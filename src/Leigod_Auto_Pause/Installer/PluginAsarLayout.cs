using System.Text;
using AsarSharp;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Leigod_Auto_Pause.Installer;

public static class PluginAsarLayout
{
    public const string OriginalMainJsRelativePath = "dist/main/main.js";
    public const string PluginEntryRelativePath = "dist/main/plugin-entry.js";
    public const string UpstreamPluginRelativePath = "dist/main/plugin-upstream.js";
    public const string PackageJsonRelativePath = "package.json";

    // Layout 1 overwrote dist/main/main.js directly and is blocked by LeiGod main.jsc's pre-ready check.
    // Layout 3 tightened the stock-loader check so modified loaders (e.g. prefixed comments) are restored too.
    // Layout 4 pairs the side-entry layout with disabling LeiGod SDK's VerifyAppAsar MD5 kill check.
    // Layout 5 adds an embedded offline upstream script plus a wrapper entry for external timeout config.
    public const int PatchLayoutVersion = 5;

    private const string StockMainJsLoader =
        "try{\"use strict\";\n" +
        "require(\"bytenode\");\n" +
        "require(\"./main.jsc\");\n" +
        "}catch(e){console.error('leigod-appmain.js error:',e);require('electron').dialog.showErrorBox('leigod-appmain.js',e+''+e.stack);process.exit(1)}";

    public static byte[] OriginalMainJsLoaderBytes => Encoding.UTF8.GetBytes(StockMainJsLoader);

    public static byte[] Apply(string extractedAsarDirectory, byte[] upstreamPluginBytes, byte[] wrapperScriptBytes)
    {
        if (upstreamPluginBytes is null || upstreamPluginBytes.Length == 0)
        {
            throw new ArgumentException("Upstream plugin script must not be empty.", nameof(upstreamPluginBytes));
        }
        if (wrapperScriptBytes is null || wrapperScriptBytes.Length == 0)
        {
            throw new ArgumentException("Wrapper script must not be empty.", nameof(wrapperScriptBytes));
        }

        var mainJsPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, OriginalMainJsRelativePath);
        var upstreamPluginPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, UpstreamPluginRelativePath);
        var pluginEntryPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, PluginEntryRelativePath);
        var packageJsonPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, PackageJsonRelativePath);

        if (!File.Exists(mainJsPath))
        {
            throw new FileNotFoundException("Original dist/main/main.js was not found in the asar.", mainJsPath);
        }

        var currentMainJs = File.ReadAllBytes(mainJsPath);
        byte[] originalMainJs;
        if (IsLoaderScript(currentMainJs))
        {
            originalMainJs = currentMainJs;
        }
        else
        {
            // A legacy patch overwrote dist/main/main.js with the plugin script. Restore the stock loader
            // because main.jsc checks this file's content before app.ready.
            originalMainJs = OriginalMainJsLoaderBytes;
            File.WriteAllBytes(mainJsPath, originalMainJs);
        }

        File.WriteAllBytes(upstreamPluginPath, upstreamPluginBytes);
        File.WriteAllBytes(pluginEntryPath, wrapperScriptBytes);

        var packageJsonText = File.ReadAllText(packageJsonPath);
        var packageJson = JObject.Parse(packageJsonText);
        packageJson["main"] = PluginEntryRelativePath;
        File.WriteAllText(packageJsonPath, packageJson.ToString(Formatting.Indented), new UTF8Encoding(false));

        return originalMainJs;
    }

    public static void Verify(
        string extractedAsarDirectory,
        byte[] expectedUpstreamPluginBytes,
        byte[] expectedWrapperBytes,
        byte[] expectedMainJsBytes)
    {
        var mainJsPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, OriginalMainJsRelativePath);
        var upstreamPluginPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, UpstreamPluginRelativePath);
        var pluginEntryPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, PluginEntryRelativePath);
        var packageJsonPath = ArchivePathSafety.CombineWithinRoot(extractedAsarDirectory, PackageJsonRelativePath);

        if (!File.Exists(pluginEntryPath))
        {
            throw new InvalidDataException($"Verification failed: {PluginEntryRelativePath} was not found in the patched app.asar.");
        }

        var actualWrapperBytes = File.ReadAllBytes(pluginEntryPath);
        if (!actualWrapperBytes.AsSpan().SequenceEqual(expectedWrapperBytes))
        {
            throw new InvalidDataException($"Verification failed: {PluginEntryRelativePath} does not match the embedded wrapper script.");
        }

        if (!File.Exists(upstreamPluginPath))
        {
            throw new InvalidDataException($"Verification failed: {UpstreamPluginRelativePath} was not found in the patched app.asar.");
        }

        var actualUpstreamBytes = File.ReadAllBytes(upstreamPluginPath);
        if (!actualUpstreamBytes.AsSpan().SequenceEqual(expectedUpstreamPluginBytes))
        {
            throw new InvalidDataException($"Verification failed: {UpstreamPluginRelativePath} does not match the embedded plugin script.");
        }

        if (!File.Exists(mainJsPath))
        {
            throw new InvalidDataException($"Verification failed: {OriginalMainJsRelativePath} was not found in the patched app.asar.");
        }

        var actualMainJs = File.ReadAllBytes(mainJsPath);
        if (!actualMainJs.AsSpan().SequenceEqual(expectedMainJsBytes) || !IsLoaderScript(actualMainJs))
        {
            throw new InvalidDataException($"Verification failed: {OriginalMainJsRelativePath} was not preserved as the original loader.");
        }

        var packageJson = JObject.Parse(File.ReadAllText(packageJsonPath));
        var entry = packageJson.Value<string>("main");
        if (!string.Equals(entry, PluginEntryRelativePath, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Verification failed: package.json main is '{entry}', expected '{PluginEntryRelativePath}'.");
        }
    }

    private static bool IsLoaderScript(byte[] content)
    {
        if (content.Length == 0 || content.Length > 1024)
        {
            return false;
        }

        var text = Encoding.UTF8.GetString(content).TrimStart();
        return text.StartsWith("try", StringComparison.Ordinal) &&
            text.Contains("require(", StringComparison.Ordinal) &&
            text.Contains("./main.jsc", StringComparison.Ordinal);
    }
}
