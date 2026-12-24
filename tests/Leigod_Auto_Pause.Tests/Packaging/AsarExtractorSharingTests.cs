using AsarSharp;

namespace Leigod_Auto_Pause.Tests.Packaging;

public class AsarExtractorSharingTests
{
    [Fact]
    public void Extract_WhenArchiveIsAlreadyOpenForSharedRead_Succeeds()
    {
        var workDir = Path.Combine(Path.GetTempPath(), "AsarShareTest_" + Path.GetRandomFileName());
        var sourceDir = Path.Combine(workDir, "src");
        var extractDir = Path.Combine(workDir, "extract");
        var archivePath = Path.Combine(workDir, "app.asar");
        Directory.CreateDirectory(Path.Combine(sourceDir, "dist", "main"));
        File.WriteAllText(Path.Combine(sourceDir, "dist", "main", "main.js"), "console.log('patched');");

        try
        {
            using (var archiver = new AsarArchiver(sourceDir, archivePath))
            {
                archiver.Archive();
            }

            using var heldHandle = File.Open(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var extractor = new AsarExtractor(archivePath, extractDir);
            extractor.Extract();

            var extractedJs = Path.Combine(extractDir, "dist", "main", "main.js");
            Assert.True(File.Exists(extractedJs));
            Assert.Equal("console.log('patched');", File.ReadAllText(extractedJs));
        }
        finally
        {
            if (Directory.Exists(workDir))
            {
                Directory.Delete(workDir, true);
            }
        }
    }
}
