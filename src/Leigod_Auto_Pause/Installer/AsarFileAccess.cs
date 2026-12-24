namespace Leigod_Auto_Pause.Installer;

public static class AsarFileAccess
{
    public static void WaitUntilExclusiveAccess(string filePath, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        Exception? lastError = null;

        while (DateTime.UtcNow <= deadline)
        {
            try
            {
                using var stream = File.Open(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                Thread.Sleep(200);
            }
        }

        throw new IOException(
            $"无法覆盖 app.asar，文件仍被占用。请先完全退出雷神加速器后再试。{lastError?.Message}",
            lastError);
    }

    public static void ReplaceFile(string sourcePath, string destinationPath, int retryCount = 10)
    {
        Exception? lastError = null;
        for (var attempt = 1; attempt <= retryCount; attempt++)
        {
            try
            {
                File.Copy(sourcePath, destinationPath, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                Thread.Sleep(200);
            }
        }

        throw new IOException(
            $"无法用新文件覆盖 app.asar。请先完全退出雷神加速器后再试。{lastError?.Message}",
            lastError);
    }
}
