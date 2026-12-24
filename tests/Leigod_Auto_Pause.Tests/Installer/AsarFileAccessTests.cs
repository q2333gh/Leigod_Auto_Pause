using Leigod_Auto_Pause.Installer;

namespace Leigod_Auto_Pause.Tests.Installer;

public class AsarFileAccessTests
{
    [Fact]
    public void WaitUntilExclusiveAccess_WhenFileIsFree_Returns()
    {
        var filePath = Path.Combine(Path.GetTempPath(), "asar-access-" + Path.GetRandomFileName() + ".asar");
        File.WriteAllText(filePath, "asar");

        try
        {
            AsarFileAccess.WaitUntilExclusiveAccess(filePath, TimeSpan.FromSeconds(1));
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void ReplaceFile_OverwritesDestination()
    {
        var sourcePath = Path.Combine(Path.GetTempPath(), "asar-src-" + Path.GetRandomFileName() + ".asar");
        var destinationPath = Path.Combine(Path.GetTempPath(), "asar-dst-" + Path.GetRandomFileName() + ".asar");
        File.WriteAllText(sourcePath, "new");
        File.WriteAllText(destinationPath, "old");

        try
        {
            AsarFileAccess.ReplaceFile(sourcePath, destinationPath);
            Assert.Equal("new", File.ReadAllText(destinationPath));
        }
        finally
        {
            File.Delete(sourcePath);
            File.Delete(destinationPath);
        }
    }
}
