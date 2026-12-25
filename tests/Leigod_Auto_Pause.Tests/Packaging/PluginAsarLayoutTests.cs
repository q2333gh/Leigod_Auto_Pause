using System.Text;
using Leigod_Auto_Pause.Installer;
using Newtonsoft.Json.Linq;
using SettingManager;

namespace Leigod_Auto_Pause.Tests.Packaging;

public class PluginAsarLayoutTests
{
    [Fact]
    public void Apply_OnFreshStockLayout_PreservesMainJsAndPointsPackageMainToPluginEntry()
    {
        using var dir = new TempAsarDirectory();
        var plugin = BuildPluginBytes("console.log('v1');\nrequire('./main.jsc');\n");

        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin);

        Assert.Equal(PluginAsarLayout.OriginalMainJsLoaderBytes, originalMainJs);
        Assert.Equal(originalMainJs, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath)));
        Assert.Equal(plugin, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath)));

        var packageJson = JObject.Parse(File.ReadAllText(dir.PathFor(PluginAsarLayout.PackageJsonRelativePath)));
        Assert.Equal("dist/main/plugin-entry.js", packageJson.Value<string>("main"));
        Assert.Equal("11.0.23", packageJson.Value<string>("version"));

        PluginAsarLayout.Verify(dir.Root, plugin, originalMainJs);
    }

    [Fact]
    public void Apply_OnLegacyPatchedMainJs_RestoresOriginalLoaderBeforeRunningPlugin()
    {
        using var dir = new TempAsarDirectory();
        var plugin = BuildPluginBytes("// legacy large script\nrequire('./main.jsc');\n", repeat: 2000);
        File.WriteAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath), plugin);

        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin);

        Assert.Equal(206, originalMainJs.Length);
        Assert.Equal(originalMainJs, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath)));
        Assert.Equal(plugin, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath)));

        PluginAsarLayout.Verify(dir.Root, plugin, originalMainJs);
    }

    [Fact]
    public void Apply_WhenVendorUsesDifferentSmallLoader_KeepsThatLoaderUnchanged()
    {
        using var dir = new TempAsarDirectory();
        var vendorLoader = Encoding.UTF8.GetBytes("try{require('./main.jsc')}catch(e){throw e}");
        File.WriteAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath), vendorLoader);
        var plugin = BuildPluginBytes("console.log('plugin');");

        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin);

        Assert.Equal(vendorLoader, originalMainJs);
        Assert.Equal(vendorLoader, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath)));
        PluginAsarLayout.Verify(dir.Root, plugin, originalMainJs);
    }

    [Fact]
    public void Apply_IsIdempotentAcrossRepeatedPatches()
    {
        using var dir = new TempAsarDirectory();
        var pluginV1 = BuildPluginBytes("v1");
        var pluginV2 = BuildPluginBytes("v2");

        var firstOriginal = PluginAsarLayout.Apply(dir.Root, pluginV1);
        var secondOriginal = PluginAsarLayout.Apply(dir.Root, pluginV2);

        Assert.Equal(firstOriginal, secondOriginal);
        Assert.Equal(pluginV2, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath)));
        PluginAsarLayout.Verify(dir.Root, pluginV2, secondOriginal);
    }

    [Fact]
    public void Verify_RejectsModifiedMainJsOrWrongEntryOrTamperedPlugin()
    {
        using var dir = new TempAsarDirectory();
        var plugin = BuildPluginBytes("console.log('plugin');");
        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin);

        File.WriteAllText(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath), "// modified loader");
        Assert.Throws<InvalidDataException>(() => PluginAsarLayout.Verify(dir.Root, plugin, originalMainJs));

        PluginAsarLayout.Apply(dir.Root, plugin);
        var packageJsonPath = dir.PathFor(PluginAsarLayout.PackageJsonRelativePath);
        File.WriteAllText(packageJsonPath, "{\"main\":\"dist/main/main.js\"}");
        Assert.Throws<InvalidDataException>(() => PluginAsarLayout.Verify(dir.Root, plugin, originalMainJs));

        PluginAsarLayout.Apply(dir.Root, plugin);
        File.WriteAllText(dir.PathFor(PluginAsarLayout.PluginEntryRelativePath), "other");
        Assert.Throws<InvalidDataException>(() => PluginAsarLayout.Verify(dir.Root, plugin, originalMainJs));
    }

    [Fact]
    public void Apply_OnCommentPrefixedLoader_RestoresStockLoader()
    {
        using var dir = new TempAsarDirectory();
        var tampered = Encoding.UTF8.GetBytes("// test\n" + Encoding.UTF8.GetString(PluginAsarLayout.OriginalMainJsLoaderBytes));
        File.WriteAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath), tampered);
        var plugin = BuildPluginBytes("console.log('plugin');");

        var originalMainJs = PluginAsarLayout.Apply(dir.Root, plugin);

        Assert.Equal(PluginAsarLayout.OriginalMainJsLoaderBytes, originalMainJs);
        Assert.Equal(originalMainJs, File.ReadAllBytes(dir.PathFor(PluginAsarLayout.OriginalMainJsRelativePath)));
        PluginAsarLayout.Verify(dir.Root, plugin, originalMainJs);
    }

    [Fact]
    public void PatchLayoutVersion_IsThreeSoLegacySettingsForceRePatch()
    {
        Assert.Equal(3, PluginAsarLayout.PatchLayoutVersion);
        Assert.True(new AppSettings().PatchLayoutVersion < PluginAsarLayout.PatchLayoutVersion);
        Assert.True(new AppSettings { PatchLayoutVersion = 2 }.PatchLayoutVersion < PluginAsarLayout.PatchLayoutVersion);
    }

    private static byte[] BuildPluginBytes(string body, int repeat = 1)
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
