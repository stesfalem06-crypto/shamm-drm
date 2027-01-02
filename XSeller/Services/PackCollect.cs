using System.IO;

namespace XSeller.Services;

/// <summary>Disk-only listing of the shop Trailers folder and Sport pack. No phone I/O.</summary>
public static class PackCollect
{
    /// <summary>Trailers and Sport Pack copy only when the shopkeeper clicks Sync.</summary>
    public const bool AutoSyncOnPlugIn = false;

    public sealed record PackFile(string LocalPath, string RelativePath);

    public sealed record PackPlan(List<PackFile> Trailers, List<PackFile> Sport, string Summary);

    public static PackPlan BuildPlan(string? trailersDir, string? sportDir)
    {
        var trailers = CollectFiles(trailersDir);
        var sport = CollectFiles(sportDir);
        var summary = $"{trailers.Count} trailer file(s), {sport.Count} sport file(s)";
        if (sport.Count > 0 && !sport.Any(f => f.RelativePath.Equals("sport-pack.json", StringComparison.OrdinalIgnoreCase)))
            summary += " (sport-pack.json missing)";
        return new PackPlan(trailers, sport, summary);
    }

    public static List<PackFile> CollectFiles(string? root)
    {
        var list = new List<PackFile>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return list;
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith('.')) continue;
            if (name.Equals("PUT_TRAILERS_HERE.txt", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Equals("PUT_SPORT_PACK_HERE.txt", StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Path.GetRelativePath(root, path).Replace('/', '\\');
            list.Add(new PackFile(path, rel));
        }
        return list;
    }

    /// <summary>
    /// Map a shop Sport relative path onto the phone folder X Player scans.
    /// Media dir uses highlights/ and reels/; Download uses Highlights/ and Reels/.
    /// </summary>
    public static string SportRemoteRelative(string relativePath, bool downloadFolder)
    {
        var rel = (relativePath ?? "").Replace('/', '\\');
        if (rel.StartsWith(@"highlights\", StringComparison.OrdinalIgnoreCase))
            return (downloadFolder ? @"Highlights\" : @"highlights\") + rel[@"highlights\".Length..];
        if (rel.StartsWith(@"Highlights\", StringComparison.OrdinalIgnoreCase))
            return (downloadFolder ? @"Highlights\" : @"highlights\") + rel[@"Highlights\".Length..];
        if (rel.StartsWith(@"reels\", StringComparison.OrdinalIgnoreCase))
            return (downloadFolder ? @"Reels\" : @"reels\") + rel[@"reels\".Length..];
        if (rel.StartsWith(@"Reels\", StringComparison.OrdinalIgnoreCase))
            return (downloadFolder ? @"Reels\" : @"reels\") + rel[@"Reels\".Length..];
        return rel;
    }
}
