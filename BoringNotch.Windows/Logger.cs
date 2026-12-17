using System;
using System.IO;

namespace BoringNotch;

internal static class Logger
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BoringNotch");

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, "log.txt");
            // keep the log small
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch { /* logging must never crash the app */ }
    }

    public static void Log(Exception ex, string? context = null) =>
        Log((context != null ? context + ": " : "") + ex);
}
