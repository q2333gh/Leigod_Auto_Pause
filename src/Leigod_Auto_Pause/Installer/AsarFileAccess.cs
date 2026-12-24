namespace Leigod_Auto_Pause.Installer;

public static class AsarFileAccess
{
    public static void ReplaceFile(string sourcePath, string destinationPath, int retryCount = 20)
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
                Thread.Sleep(250);
            }
        }

        throw new IOException(
            $"Unable to overwrite app.asar because it is still in use. Close LeiGod and any program that opened the file, then try again. {lastError?.Message}",
            lastError);
    }
}
