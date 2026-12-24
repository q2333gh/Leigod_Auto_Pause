using Leigod_Auto_Pause.Installer;

namespace Leigod_Auto_Pause.Tests.Installer;

public class LeigodProcessCloserTests
{
    [Fact]
    public void IsProcessInInstallDirectory_WhenProcessLivesInInstallRoot_ReturnsTrue()
    {
        Assert.True(LeigodProcessCloser.IsProcessInInstallDirectory(
            @"X:\app2\LeiGod_Acc\leigod.exe",
            @"X:\app2\LeiGod_Acc"));
    }

    [Fact]
    public void IsProcessInInstallDirectory_WhenProcessLivesInChildDirectory_ReturnsTrue()
    {
        Assert.True(LeigodProcessCloser.IsProcessInInstallDirectory(
            @"X:\app2\LeiGod_Acc\resources\helper.exe",
            @"X:\app2\LeiGod_Acc"));
    }

    [Fact]
    public void IsProcessInInstallDirectory_WhenProcessIsOutsideInstallRoot_ReturnsFalse()
    {
        Assert.False(LeigodProcessCloser.IsProcessInInstallDirectory(
            @"C:\Program Files\Other\leigod.exe",
            @"X:\app2\LeiGod_Acc"));
    }

    [Fact]
    public void CloseProcessesForInstallDirectory_WhenNoProcessesAreRunning_ReturnsZero()
    {
        var closer = new LeigodProcessCloser(
            getProcessesByName: _ => [],
            getProcessPath: _ => null,
            closeProcess: _ => false);

        var closedCount = closer.CloseProcessesForInstallDirectory(@"X:\app2\LeiGod_Acc");

        Assert.Equal(0, closedCount);
    }
}
