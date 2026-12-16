namespace ResourceLens;

internal static class Log
{
    static readonly object Gate = new();
    static string LogPath => Path.Combine(AppSettings.DataDir, "errors.log");

    public static void Write(string where, Exception ex) => Write($"{where}: {ex}");

    /// <summary>
    /// Set by the MCP mode: it must not create anything in the data folder, so what would go to errors.log goes to
    /// stderr (stdout carries only protocol messages).
    /// </summary>
    internal static bool ToStderr;

    public static void Write(string message)
    {
        if (ToStderr)
        {
            try { Console.Error.WriteLine("resourcelens: " + message.Replace('\r', ' ').Replace('\n', ' ')); } catch { }
            return;
        }
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppSettings.DataDir);
                var fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 1_000_000) fi.Delete();
                File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
