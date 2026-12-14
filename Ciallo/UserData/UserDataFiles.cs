namespace Ciallo.UserData;

internal static class UserDataFiles
{
    internal static void WriteAtomic(string path, byte[] content, DateTime? modified = null)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew,
                       FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                stream.Flush(true);
            }
            if (modified.HasValue) File.SetLastWriteTimeUtc(temporaryPath, modified.Value);
            File.Move(temporaryPath, path, true);
        }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Serilog.Log.Error(error, "UserDataCleanupFailed");
            }
        }
    }
}
