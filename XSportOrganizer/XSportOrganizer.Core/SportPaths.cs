namespace XSportOrganizer.Core;

public static class SportPaths
{
    public static string ResolveSportRoot(string outputRoot)
    {
        if (string.IsNullOrWhiteSpace(outputRoot))
            throw new ArgumentException("Output folder is required.", nameof(outputRoot));

        var full = Path.GetFullPath(outputRoot);
        var name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (name.Equals("Sport", StringComparison.OrdinalIgnoreCase))
            return full;
        return Path.Combine(full, "Sport");
    }

    public static string RelativeFolder(SportCategory category, SportLeague league)
    {
        var categoryFolder = SportContract.CategoryFolder(category);
        if (league == SportLeague.General)
            return Path.Combine("Sport", categoryFolder);
        return Path.Combine("Sport", categoryFolder, SportContract.LeagueFolder(league));
    }

    public static string DestinationDirectory(string outputRoot, SportCategory category, SportLeague league)
    {
        var sportRoot = ResolveSportRoot(outputRoot);
        var categoryFolder = SportContract.CategoryFolder(category);
        if (league == SportLeague.General)
            return Path.Combine(sportRoot, categoryFolder);
        return Path.Combine(sportRoot, categoryFolder, SportContract.LeagueFolder(league));
    }

    public static string DestinationPath(string outputRoot, string originalFileName, SportCategory category, SportLeague league)
    {
        var dir = DestinationDirectory(outputRoot, category, league);
        var name = SportFileName.Build(originalFileName, category, league);
        return Path.Combine(dir, name);
    }

    public static string PreviewRelativePath(string originalFileName, SportCategory category, SportLeague league)
    {
        return Path.Combine(RelativeFolder(category, league), SportFileName.Build(originalFileName, category, league));
    }
}
