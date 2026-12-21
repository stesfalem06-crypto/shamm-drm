namespace Watermark.Core;

public static class VideoFiles
{
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".3gp", ".mkv", ".webm", ".avi"
    };

    public static bool IsSupportedExtension(string path) =>
        Extensions.Contains(Path.GetExtension(path));

    public static IReadOnlyList<string> Collect(IEnumerable<string> inputs)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var input in inputs)
        {
            if (string.IsNullOrWhiteSpace(input))
                continue;

            if (File.Exists(input))
            {
                Add(input, results, seen);
                continue;
            }

            if (!Directory.Exists(input))
                continue;

            foreach (var file in Directory.EnumerateFiles(input, "*", SearchOption.AllDirectories))
                Add(file, results, seen);
        }

        results.Sort(StringComparer.OrdinalIgnoreCase);
        return results;
    }

    public static string RelativeUnder(string root, string file)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                       + Path.DirectorySeparatorChar;
        var fullFile = Path.GetFullPath(file);
        if (fullFile.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            return fullFile[fullRoot.Length..];
        return Path.GetFileName(file);
    }

    public static string SanitizeShopFolder(string shop)
    {
        var trimmed = shop.Trim();
        if (trimmed.Length == 0)
            return "shop";

        var invalid = Path.GetInvalidFileNameChars();
        var chars = trimmed.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var name = new string(chars).Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(name) ? "shop" : name;
    }

    private static void Add(string file, List<string> results, HashSet<string> seen)
    {
        if (!IsSupportedExtension(file))
            return;
        var full = Path.GetFullPath(file);
        if (seen.Add(full))
            results.Add(full);
    }
}
