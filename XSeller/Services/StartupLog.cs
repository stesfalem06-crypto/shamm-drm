using System.IO;

namespace XSeller.Services;

/// <summary>
/// Startup diagnostics in a user-writable folder. Never throws.
/// Primary: Documents\XSeller\startup.log. Fallback: %TEMP%\xseller-startup.log.
/// </summary>
public static class StartupLog
{
    public static string PrimaryPath => Path.Combine(FirstRunBootstrap.DocsRoot, "startup.log");
    public static string FallbackPath => Path.Combine(Path.GetTempPath(), "xseller-startup.log");

    public static void Write(string message)
    {
        var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine;
        if (!TryAppend(PrimaryPath, line))
            TryAppend(FallbackPath, line);
    }

    public static void Write(Exception ex, string context) =>
        Write(context + ": " + ex);

    private static bool TryAppend(string path, string line)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.AppendAllText(path, line);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
