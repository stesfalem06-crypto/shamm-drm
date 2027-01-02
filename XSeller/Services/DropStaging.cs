using System.IO;
using System.Runtime.InteropServices;

namespace XSeller.Services;

/// <summary>
/// Temporary copies used only for drag and paste. Original library files are
/// never moved or deleted. Cleanup touches only %TEMP%\XSellerDrop.
/// </summary>
public static class DropStaging
{
    public static string Root => Path.Combine(Path.GetTempPath(), "XSellerDrop");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr security);

    public static string NewStageDir()
    {
        var dir = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Hard-link when the temp folder is on the same volume, otherwise copy.</summary>
    public static void PlaceFile(string source, string dest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (File.Exists(dest)) File.Delete(dest);
        try
        {
            if (CreateHardLink(dest, source, IntPtr.Zero)) return;
        }
        catch { }
        File.Copy(source, dest, overwrite: true);
    }

    public static void EnsureSpace(long bytesNeeded)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(Root));
            if (string.IsNullOrEmpty(root)) return;
            var free = new DriveInfo(root).AvailableFreeSpace;
            const long reserve = 64L * 1024 * 1024;
            if (free < bytesNeeded + reserve)
                throw new IOException($"Not enough free space to prepare this copy. Need about {bytesNeeded / (1024 * 1024)} MB free on {root}.");
        }
        catch (IOException) { throw; }
        catch { }
    }

    public static bool IsStagePath(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>Delete one stage folder. Refuses any path outside the stage root.</summary>
    public static void DeleteStage(string? stageDir)
    {
        if (string.IsNullOrWhiteSpace(stageDir) || !IsStagePath(stageDir)) return;
        try
        {
            if (Directory.Exists(stageDir)) Directory.Delete(stageDir, recursive: true);
        }
        catch { }
    }

    public static void CleanupOld(TimeSpan maxAge)
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            var cutoff = DateTime.UtcNow - maxAge;
            foreach (var dir in Directory.EnumerateDirectories(Root))
            {
                try
                {
                    if (Directory.GetCreationTimeUtc(dir) < cutoff) DeleteStage(dir);
                }
                catch { }
            }
        }
        catch { }
    }

    /// <summary>
    /// Staged copies stay until they are a day old and no pending phone watch
    /// still needs them. A slow multi-GB paste must still be able to read them.
    /// </summary>
    public static void CleanupUnwatched(IEnumerable<string> watchedStageDirs)
    {
        var keep = new HashSet<string>(watchedStageDirs.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!Directory.Exists(Root)) return;
            var cutoff = DateTime.UtcNow - TimeSpan.FromHours(24);
            foreach (var dir in Directory.EnumerateDirectories(Root))
            {
                if (keep.Contains(dir)) continue;
                try
                {
                    if (Directory.GetCreationTimeUtc(dir) < cutoff) DeleteStage(dir);
                }
                catch { }
            }
        }
        catch { }
    }
}
