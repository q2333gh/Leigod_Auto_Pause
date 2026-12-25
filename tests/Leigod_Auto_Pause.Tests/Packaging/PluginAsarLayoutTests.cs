using System.Text;
using Leigod_Auto_Pause.Installer;
using Newtonsoft.Json.Linq;
using SettingManager;

namespace Leigod_Auto_Pause.Tests.Packaging;

public class PluginAsarLayoutTests
{
    [Fact]
    public void Apply_OnFreshStockLayout_PreservesMainJsAndWritesUpstreamPlusWrapper()
    {
        using var dir = new TempAsarDirectory();
        var plugin = BuildBytes("console.log('v1');\nrequire('./main.jsc');\n");
        var wrapper = BuildBytes("require('./plugin-upstream.js');\n");

        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin, wrapper);

        Assert.Equal(PluginAsarLayout.OriginalMainJsLoaderBytes, originalMainJs);
        Assert.Equal(originalMainJs, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath)));
        Assert.Equal(plugin, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.UpstreamPluginRelativePath)));
        Assert.Equal(wrapper, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath)));

        var packageJson = JObject.Parse(File.ReadAllText(dir.PathFor(PluginAsarLayout.PackageJsonRelativePath)));
        Assert.Equal("dist/main/plugin-entry.js", packageJson.Value<string>("main"));
        Assert.Equal("11.0.23", packageJson.Value<string>("version"));

        PluginAsarLayout.Verify(dir.Root, plugin, wrapper, originalMainJs);
    }

    [Fact]
    public void Apply_OnLegacyPatchedMainJs_RestoresOriginalLoaderBeforeRunningWrapper()
    {
        using var dir = new TempAsarDirectory();
        var plugin = BuildBytes("// legacy large script\nrequire('./main.jsc');\n", repeat: 2000);
        var wrapper = BuildBytes("require('./plugin-upstream.js');\n");
        File.WriteAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath), plugin);

        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin, wrapper);

        Assert.Equal(206, originalMainJs.Length);
        Assert.Equal(originalMainJs, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath)));
        Assert.Equal(plugin, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.UpstreamPluginRelativePath)));
        Assert.Equal(wrapper, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath)));

        PluginAsarLayout.Verify(dir.Root, plugin, wrapper, originalMainJs);
    }

    [Fact]
    public void Apply_WhenVendorUsesDifferentSmallLoader_KeepsThatLoaderUnchanged()
    {
        using var dir = new TempAsarDirectory();
        var vendorLoader = Encoding.UTF8.GetBytes("try{require('./main.jsc')}catch(e){throw e}");
        File.WriteAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath), vendorLoader);
        var plugin = BuildBytes("console.log('plugin');");
        var wrapper = BuildBytes("require('./plugin-upstream.js');");

        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin, wrapper);

        Assert.Equal(vendorLoader, originalMainJs);
        Assert.Equal(vendorLoader, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath)));
        PluginAsarLayout.Verify(dir.Root, plugin, wrapper, originalMainJs);
    }

    [Fact]
    public void Apply_IsIdempotentAcrossRepeatedPatches()
    {
        using var dir = new TempAsarDirectory();
        var pluginV1 = BuildBytes("v1");
        var pluginV2 = BuildBytes("v2");
        var wrapper = BuildBytes("require('./plugin-upstream.js');");

        var firstOriginal = PluginAsarLayout.Apply(dir.Root, pluginV1, wrapper);
        var secondOriginal = PluginAsarLayout.Apply(dir.Root, pluginV2, wrapper);

        Assert.Equal(firstOriginal, secondOriginal);
        Assert.Equal(pluginV2, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.UpstreamPluginRelativePath)));
        Assert.Equal(wrapper, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath)));
        PluginAsarLayout.Verify(dir.Root, pluginV2, wrapper, secondOriginal);
    }

    [Fact]
    public void Verify_RejectsModifiedMainJsOrWrongEntryOrTamperedScripts()
    {
        using var dir = new TempAsarDirectory();
        var plugin = BuildBytes("console.log('plugin');");
        var wrapper = BuildBytes("require('./plugin-upstream.js');");
        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin, wrapper);

        File.WriteAllText(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath), "// modified loader");
        Assert.Throws<InvalidDataException>(() => PluginAsarLayout.Verify(dir.Root, plugin, wrapper, originalMainJs));

        PluginAsarLayout.Apply(dir.Root, plugin, wrapper);
        var packageJsonPath = dir.PathFor(PluginAsarLayout.PackageJsonRelativePath);
        File.WriteAllText(packageJsonPath, "{\"main\":\"dist/main/main.js\"}");
        Assert.Throws<InvalidDataException>(() => PluginAsarLayout.Verify(dir.Root, plugin, wrapper, originalMainJs));

        PluginAsarLayout.Apply(dir.Root, plugin, wrapper);
        File.WriteAllText(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath), "other");
        Assert.Throws<InvalidDataException>(() => PluginAsarLayout.Verify(dir.Root, plugin, wrapper, originalMainJs));

        PluginAsarLayout.Apply(dir.Root, plugin, wrapper);
        File.WriteAllText(dir.PathFor(PluginAsarLayout.UpstreamPluginRelativePath), "other");
        Assert.Throws<InvalidDataException>(() => PluginAsarLayout.Verify(dir.Root, plugin, wrapper, originalMainJs));
    }

    [Fact]
    public void PatchLayoutVersion_IsFiveSoLegacySettingsForceRePatch()
    {
        Assert.Equal(5, PluginAsarLayout.PatchLayoutVersion);
        Assert.True(new AppSettings().PatchLayoutVersion < PluginAsarLayout.PatchLayoutVersion);
        Assert.True(new AppSettings { PatchLayoutVersion = 4 }.PatchLayoutVersion < PluginAsarLayout.PatchLayoutVersion);
    }

    private static byte[] BuildBytes(string body, int repeat = 1)
    {
        return Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(body, repeat)));
    }

    private sealed class TempAsarDirectory : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "leigod-layout-tests-" + Guid.NewGuid().ToString("N"));

        public TempAsarDirectory()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Path.Combine(Root, "dist", "main"));
            File.WriteAllBytes(
                PathFor(PluginAsarLayout.OriginalMainJsRelativePath),
                PluginAsarLayout.OriginalMainJsLoaderBytes);
            File.WriteAllText(
                PathFor(PluginAsarLayout.PackageJsonRelativePath),
                "{\"name\":\"leigod-electron-app\",\"version\":\"11.0.23\",\"main\":\"dist/main/main.js\"}");
        }

        public string PathFor(string relativePath)
        {
            return Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        public void Dispose()
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
    }
}
