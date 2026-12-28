namespace XSportOrganizer.Core;

public static class VideoScan
{
    public static List<string> Collect(IEnumerable<string> paths)
    {
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            try
            {
                if (File.Exists(raw))
                {
                    AddFile(raw, found, seen);
                    continue;
                }

                if (!Directory.Exists(raw)) continue;
                foreach (var file in Directory.EnumerateFiles(raw, "*", SearchOption.AllDirectories))
                    AddFile(file, found, seen);
            }
            catch (Exception)
            {
                // Skip unreadable paths; the UI reports how many files were added.
            }
        }

        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;
    }

    private static void AddFile(string path, List<string> found, HashSet<string> seen)
    {
        if (!SportContract.IsVideoFile(path)) return;
        var full = Path.GetFullPath(path);
        if (seen.Add(full))
            found.Add(full);
    }
}
