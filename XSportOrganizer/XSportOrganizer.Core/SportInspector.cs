namespace XSportOrganizer.Core;

public sealed class InspectRow
{
    public required string Path { get; init; }
    public required string FileName { get; init; }
    public required string SizeLabel { get; init; }
    public long SizeBytes { get; init; }
    public SportCategory? Category { get; init; }
    public SportLeague League { get; init; }
    public string CleanTitle { get; init; } = "";
    public string FolderCategory { get; init; } = "";
    public string FolderLeague { get; init; } = "";
    public string Issue { get; init; } = "";
    public bool NeedsClean { get; init; }
}

public static class SportInspector
{
    public static List<InspectRow> Scan(string outputOrSportRoot)
    {
        var sportRoot = SportPaths.ResolveSportRoot(outputOrSportRoot);
        var rows = new List<InspectRow>();
        if (!Directory.Exists(sportRoot))
            return rows;

        foreach (var file in Directory.EnumerateFiles(sportRoot, "*", SearchOption.AllDirectories))
        {
            if (!SportContract.IsVideoFile(file)) continue;
            rows.Add(InspectFile(sportRoot, file));
        }

        rows.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return rows;
    }

    public static OrganizeBatchResult Clean(
        string outputOrSportRoot,
        IProgress<(int Done, int Total, string File)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var sportRoot = SportPaths.ResolveSportRoot(outputOrSportRoot);
        var rows = Scan(sportRoot).Where(r => r.NeedsClean && r.Category is not null).ToList();
        var requests = rows.Select(r => new OrganizeRequest
        {
            SourcePath = r.Path,
            Category = r.Category!.Value,
            League = r.League
        }).ToList();

        return SportOrganizer.Run(requests, outputOrSportRoot, OrganizeMode.Move, progress, cancellationToken);
    }

    public static InspectRow InspectFile(string sportRoot, string file)
    {
        var info = new FileInfo(file);
        var parsed = SportFileName.Parse(info.Name);
        var relative = Path.GetRelativePath(sportRoot, file);
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        SportCategory? folderCategory = null;
        SportLeague folderLeague = SportLeague.General;
        var folderCategoryName = "";
        var folderLeagueName = "";

        if (parts.Length >= 2 && SportContract.TryParseCategoryFolder(parts[0], out var cat))
        {
            folderCategory = cat;
            folderCategoryName = SportContract.CategoryFolder(cat);
            if (parts.Length >= 3 && SportContract.TryParseLeagueFolder(parts[1], out var folderLeagueParsed))
            {
                folderLeague = folderLeagueParsed;
                folderLeagueName = SportContract.LeagueFolder(folderLeagueParsed);
            }
        }

        var category = parsed.Category ?? folderCategory ?? SportGuess.GuessCategory(info.Name, Path.GetDirectoryName(file));
        var league = parsed.HadLeagueTag
            ? parsed.League
            : folderLeague != SportLeague.General
                ? folderLeague
                : SportGuess.GuessLeague(info.Name, Path.GetDirectoryName(file)) ?? SportLeague.General;

        var issues = new List<string>();
        if (parsed.Category is null)
            issues.Add("missing category tag");
        if (folderCategory is null)
            issues.Add("not in Highlights/Reels/News");
        if (parsed.Category is { } taggedCat && folderCategory is { } dirCat && taggedCat != dirCat)
            issues.Add("category tag does not match folder");
        if (parsed.HadLeagueTag && folderLeague != parsed.League)
            issues.Add("league tag does not match folder");
        if (!parsed.HadLeagueTag && folderLeague != SportLeague.General)
            issues.Add("missing league tag");

        var expectedName = category is { } c
            ? SportFileName.Build(info.Name, c, league)
            : info.Name;
        if (!info.Name.Equals(expectedName, StringComparison.Ordinal))
            issues.Add("filename is not in X Player format");

        if (category is { } expectedCat)
        {
            var expectedDir = league == SportLeague.General
                ? Path.Combine(sportRoot, SportContract.CategoryFolder(expectedCat))
                : Path.Combine(sportRoot, SportContract.CategoryFolder(expectedCat), SportContract.LeagueFolder(league));
            var actualDir = Path.GetDirectoryName(Path.GetFullPath(file)) ?? "";
            if (!string.Equals(Path.GetFullPath(expectedDir), Path.GetFullPath(actualDir), StringComparison.OrdinalIgnoreCase))
                issues.Add("file is in the wrong folder");
        }

        return new InspectRow
        {
            Path = info.FullName,
            FileName = info.Name,
            SizeBytes = info.Exists ? info.Length : 0,
            SizeLabel = FormatSize(info.Exists ? info.Length : 0),
            Category = category,
            League = league,
            CleanTitle = parsed.CleanTitle,
            FolderCategory = folderCategoryName,
            FolderLeague = folderLeagueName,
            Issue = issues.Count == 0 ? "OK" : string.Join("; ", issues.Distinct()),
            NeedsClean = issues.Count > 0 && category is not null
        };
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = -1;
        do
        {
            value /= 1024;
            unit++;
        } while (value >= 1024 && unit < units.Length - 1);
        return value.ToString(value >= 10 ? "0" : "0.0") + " " + units[unit];
    }
}
