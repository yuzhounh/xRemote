namespace XRemote.ControlHost;

internal static class ServiceLog
{
    private static readonly object Gate = new();
    private static string? DirectoryPath;

    public static void Open(string directory) => DirectoryPath = directory;

    public static void Write(string message)
    {
        if (string.IsNullOrEmpty(DirectoryPath)) return;
        Append(Path.Combine(DirectoryPath, "service.log"), $"{DateTimeOffset.UtcNow:O} {message}");
    }

    public static void Append(string path, string line)
    {
        lock (Gate)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 1024 * 1024)
                {
                    var previous = path + ".1";
                    if (File.Exists(previous)) File.Delete(previous);
                    File.Move(path, previous);
                }
                File.AppendAllText(path, line.EndsWith('\n') ? line : line + "\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
