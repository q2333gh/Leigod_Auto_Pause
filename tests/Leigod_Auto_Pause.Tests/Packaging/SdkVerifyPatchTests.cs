using Leigod_Auto_Pause.Installer;

namespace Leigod_Auto_Pause.Tests.Packaging;

public class SdkVerifyPatchTests
{
    [Fact]
    public void TryPatchBytes_OnOfficialPattern_PatchesJeToNopNop()
    {
        var source = BuildImage(unpatchedCount: 1);
        var status = SdkVerifyPatch.TryPatchBytes(source, out var result);

        Assert.Equal(SdkPatchStatus.Applied, status);
        Assert.Equal(source.Length, result.Length);
        Assert.True(SdkVerifyPatch.IsPatchedBytes(result));
        // Everything except the 2 patched bytes is unchanged.
        int diffs = source.Zip(result, (a, b) => a != b ? 1 : 0).Sum();
        Assert.Equal(2, diffs);
    }

    [Fact]
    public void TryPatchBytes_IsIdempotentOnAlreadyPatchedImage()
    {
        var source = BuildImage(unpatchedCount: 1);
        SdkVerifyPatch.TryPatchBytes(source, out var patched);

        var status2 = SdkVerifyPatch.TryPatchBytes(patched, out var result2);

        Assert.Equal(SdkPatchStatus.AlreadyApplied, status2);
        Assert.Equal(patched, result2);
    }

    [Fact]
    public void TryPatchBytes_RefusesUnknownOrAmbiguousImages()
    {
        var unknown = new byte[4096];
        var statusUnknown = SdkVerifyPatch.TryPatchBytes(unknown, out var r1);
        Assert.Equal(SdkPatchStatus.PatternNotFound, statusUnknown);
        Assert.Equal(unknown, r1);

        var ambiguous = BuildImage(unpatchedCount: 2);
        var statusAmb = SdkVerifyPatch.TryPatchBytes(ambiguous, out var r2);
        Assert.Equal(SdkPatchStatus.PatternAmbiguous, statusAmb);
        Assert.Equal(ambiguous, r2);
    }

    [Fact]
    public void EnsurePatchedForInstall_PatchesFileOnceAndWritesBackupOnlyOnce()
    {
        var installRoot = Path.Combine(Path.GetTempPath(), "leigod-sdk-patch-tests-" + Guid.NewGuid().ToString("N"));
        var sdkDir = Path.Combine(installRoot, "resources", "leishenSdk");
        Directory.CreateDirectory(sdkDir);
        var sdkExe = Path.Combine(sdkDir, "leishenSdk.exe");
        var backup = sdkExe + ".autopause-bak";

        try
        {
            var official = BuildImage(unpatchedCount: 1);
            File.WriteAllBytes(sdkExe, official);

            var logs = new List<string>();
            Assert.True(SdkVerifyPatch.EnsurePatchedForInstall(installRoot, logs.Add));
            Assert.True(File.Exists(backup));
            Assert.Equal(official, File.ReadAllBytes(backup));
            Assert.True(SdkVerifyPatch.IsPatchedBytes(File.ReadAllBytes(sdkExe)));
            Assert.Contains(logs, m => m.Contains("applied and verified"));

            // Re-running is a no-op and does not overwrite the original backup.
            var patchedNow = File.ReadAllBytes(sdkExe);
            Assert.True(SdkVerifyPatch.EnsurePatchedForInstall(installRoot, logs.Add));
            Assert.Equal(patchedNow, File.ReadAllBytes(sdkExe));
            Assert.Equal(official, File.ReadAllBytes(backup));
            Assert.Contains(logs, m => m.Contains("already applied"));
        }
        finally
        {
            if (Directory.Exists(installRoot))
            {
                Directory.Delete(installRoot, recursive: true);
            }
        }
    }

    private static byte[] BuildImage(int unpatchedCount)
    {
        var bytes = new byte[1024];
        Array.Fill(bytes, (byte)0x42);
        // already-patched pattern
        byte[] patchedPat = [0x83, 0xB8, 0xC8, 0x02, 0x00, 0x00, 0x01, 0x90];
        byte[] unpatchedPat = [0x83, 0xB8, 0xC8, 0x02, 0x00, 0x00, 0x01, 0x74];
        int pos = 32;
        for (int i = 0; i < unpatchedCount; i++)
        {
            Array.Copy(unpatchedPat, 0, bytes, pos, unpatchedPat.Length);
            bytes[pos + unpatchedPat.Length] = 0x47;
            pos += 32;
        }
        if (unpatchedCount == 0)
        {
            Array.Copy(patchedPat, 0, bytes, 32, patchedPat.Length);
        }
        return bytes;
    }
}
