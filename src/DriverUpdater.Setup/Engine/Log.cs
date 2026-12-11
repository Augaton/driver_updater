namespace DriverUpdater.Setup;

/// <summary>The /LOG=file of the command line: one line per step, and the error in full when it fails. Nothing without it.</summary>
public static class Log
{
    static string? path;
    static readonly object Gate = new();

    public static void Open(string? file) => path = file;

    public static void Write(string line)
    {
        if (path is null) return;
        lock (Gate)
        {
            try { File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss} {line}{Environment.NewLine}"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { path = null; }
        }
    }
}
