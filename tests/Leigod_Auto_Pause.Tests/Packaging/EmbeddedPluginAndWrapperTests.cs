using System.Diagnostics;
using Leigod_Auto_Pause.Installer;

namespace Leigod_Auto_Pause.Tests.Packaging;

public class EmbeddedPluginAndWrapperTests
{
    [Fact]
    public void EmbeddedUpstreamScript_MatchesRepositoryMainJsExactly()
    {
        var embedded = PluginScriptAssets.LoadUpstreamPluginBytes();
        var projectRoot = ResolveProjectRoot();
        var repoMainJs = File.ReadAllBytes(Path.Combine(projectRoot, "main.js"));

        Assert.Equal(repoMainJs, embedded);
    }

    [Fact]
    public void WrapperScript_IsNonEmptyAndRunsPureConfigTestsInNodeWhenAvailable()
    {
        var wrapperBytes = PluginScriptAssets.LoadWrapperScriptBytes();
        Assert.True(wrapperBytes.Length > 1000);

        if (!IsNodeAvailable())
        {
            return; // Keep CI independent of Node if a runner image ever lacks it.
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "leigod-wrapper-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var wrapperPath = Path.Combine(tempDir, "plugin-wrapper.js");
            File.WriteAllBytes(wrapperPath, wrapperBytes);

            // Syntax check first.
            RunNode("--check \"" + wrapperPath + "\"");

            // Pure function tests: config normalization, script matching, prime script.
            var testScript = Path.Combine(tempDir, "run-tests.js");
            File.WriteAllText(testScript, """
const assert = require('assert');
const w = require('./plugin-wrapper.js');
assert.strictEqual(w.validateTimeoutMs(60000), 60000);
assert.strictEqual(w.validateTimeoutMs(500), null);
assert.strictEqual(w.validateTimeoutMs(null), null);
assert.strictEqual(w.validateTimeoutMs('abc'), null);
assert.deepStrictEqual(w.normalizeConfig({ graceTimeoutMs: 60000, startupWaitTimeoutMs: -1 }), { graceTimeoutMs: 60000, startupWaitTimeoutMs: null });
assert.deepStrictEqual(w.normalizeConfig(null), { graceTimeoutMs: null, startupWaitTimeoutMs: null });
assert.strictEqual(w.isLocalStorageGetFor("localStorage.getItem('leigod_grace_time')", 'leigod_grace_time'), true);
assert.strictEqual(w.isLocalStorageGetFor('localStorage.getItem("leigod_grace_time") ;', 'leigod_grace_time'), true);
assert.strictEqual(w.isLocalStorageGetFor('const a = localStorage.getItem("leigod_grace_time") || "600000";', 'leigod_grace_time'), false);
const s = w.buildPrimeAndReturnScript('leigod_grace_time', '60000');
assert.ok(s.includes('localStorage.setItem') && s.includes('60000'));
console.log('wrapper pure tests passed');
""");
            var output = RunNode("\"" + testScript + "\"", cwd: tempDir);
            Assert.Contains("wrapper pure tests passed", output);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static bool IsNodeAvailable()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "node",
                Arguments = "--version",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (p is null) return false;
            p.WaitForExit(10000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static string RunNode(string arguments, string? cwd = null)
    {
        using var p = Process.Start(new ProcessStartInfo
        {
            FileName = "node",
            Arguments = arguments,
            WorkingDirectory = cwd ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        })!;
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(20000);
        Assert.True(p.ExitCode == 0, $"node exited with {p.ExitCode}.\nstdout: {stdout}\nstderr: {stderr}");
        return stdout;
    }

    private static string ResolveProjectRoot()
    {
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    }
}
