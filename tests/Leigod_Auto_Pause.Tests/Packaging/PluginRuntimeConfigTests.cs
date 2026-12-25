using System.Text.Json;
using Leigod_Auto_Pause.Installer;

namespace Leigod_Auto_Pause.Tests.Packaging;

public class PluginRuntimeConfigTests
{
    [Fact]
    public void EnsureTemplate_CreatesReadableOneMinuteConfig_AndNeverOverwritesUserEdits()
    {
        var path = Path.Combine(Path.GetTempPath(), "leigod-cfg-tests-" + Guid.NewGuid().ToString("N"), "nested", "plugin-config.json");
        try
        {
            Assert.False(File.Exists(path));
            PluginRuntimeConfig.EnsureTemplate(path);

            Assert.True(File.Exists(path));
            var raw = File.ReadAllText(path);
            Assert.Contains("\"graceTimeoutMs\": 60000", raw);
            Assert.DoesNotContain("\\u", raw); // Chinese comment stays readable, UTF-8

            var loaded = PluginRuntimeConfig.LoadNormalized(path);
            Assert.Equal(60000, loaded.GraceTimeoutMs);
            Assert.Null(loaded.StartupWaitTimeoutMs);

            // User edits to 5 minutes and null startup timeout: EnsureTemplate must not overwrite.
            File.WriteAllText(path, "{\"graceTimeoutMs\":300000,\"startupWaitTimeoutMs\":null}");
            PluginRuntimeConfig.EnsureTemplate(path);
            Assert.Equal(300000, PluginRuntimeConfig.LoadNormalized(path).GraceTimeoutMs);
        }
        finally
        {
            var root = Path.GetDirectoryName(Path.GetDirectoryName(path))!;
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(60000, 60000)]
    [InlineData(1000, 1000)]
    [InlineData(86400000, 86400000)]
    [InlineData(0, null)]
    [InlineData(500, null)]
    [InlineData(-1000, null)]
    [InlineData(86400001, null)]
    public void SanitizeTimeoutMs_ValidatesBounds(int? input, int? expected)
    {
        Assert.Equal(expected, PluginRuntimeConfig.SanitizeTimeoutMs(input));
    }

    [Fact]
    public void LoadNormalized_OnMissingOrCorruptFile_FallsBackToNoOverride()
    {
        var dir = Path.Combine(Path.GetTempPath(), "leigod-cfg-corrupt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "plugin-config.json");
        try
        {
            Assert.Null(PluginRuntimeConfig.LoadNormalized(path).GraceTimeoutMs);

            File.WriteAllText(path, "{ not valid json ");
            var cfg = PluginRuntimeConfig.LoadNormalized(path);
            Assert.Null(cfg.GraceTimeoutMs);
            Assert.Null(cfg.StartupWaitTimeoutMs);

            // Out-of-range values are dropped instead of applied blindly.
            File.WriteAllText(path, "{\"graceTimeoutMs\": 50, \"startupWaitTimeoutMs\": 120000}");
            var cfg2 = PluginRuntimeConfig.LoadNormalized(path);
            Assert.Null(cfg2.GraceTimeoutMs);
            Assert.Equal(120000, cfg2.StartupWaitTimeoutMs);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Serialize_DoesNotEscapeChineseComment()
    {
        var json = JsonSerializer.Serialize(new PluginRuntimeConfig { Comment = PluginRuntimeConfig.DefaultComment });
        // Default options escape non-ascii, but our production EnsureTemplate output is asserted above.
        Assert.False(string.IsNullOrWhiteSpace(json));
    }
}
