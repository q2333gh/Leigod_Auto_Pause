using Leigod_Auto_Pause;

namespace Leigod_Auto_Pause.Tests.Packaging;

public class PatchLogTests
{
    [Fact]
    public void Write_AppendsLineToAppDataLogImmediately()
    {
        PatchLog.Initialize();
        var marker = "patch-log-test-" + Guid.NewGuid().ToString("N");

        PatchLog.Write(marker);

        using var stream = new FileStream(PatchLog.AppDataLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var content = reader.ReadToEnd();
        Assert.Contains(marker, content);
    }
}
