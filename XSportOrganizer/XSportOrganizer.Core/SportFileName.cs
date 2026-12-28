using System.Text;
using System.Text.RegularExpressions;

namespace XSportOrganizer.Core;

public sealed class ParsedSportName
{
    public required string OriginalFileName { get; init; }
    public required string Extension { get; init; }
    public required string CleanTitle { get; init; }
    public SportCategory? Category { get; init; }
    public SportLeague League { get; init; } = SportLeague.General;
    public bool HadCategoryTag { get; init; }
    public bool HadLeagueTag { get; init; }
}

public static class SportFileName
{
    private static readonly Regex BracketTag = new(@"\[[^\]]+\]", RegexOptions.Compiled);
    private static readonly Regex MultiSpace = new(@"\s+", RegexOptions.Compiled);
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    public static ParsedSportName Parse(string fileName)
    {
        var name = Path.GetFileName(fileName);
        var ext = Path.GetExtension(name);
        var stem = string.IsNullOrEmpty(ext) ? name : name[..^ext.Length];

        SportCategory? category = null;
        SportLeague league = SportLeague.General;
        var hadCategory = false;
        var hadLeague = false;

        foreach (Match match in BracketTag.Matches(stem))
        {
            var tag = match.Value;
            if (SportContract.TryParseCategoryTag(tag, out var parsedCategory))
            {
                category = parsedCategory;
                hadCategory = true;
            }
            else if (SportContract.TryParseLeagueTag(tag, out var parsedLeague))
            {
                league = parsedLeague;
                hadLeague = true;
            }
        }

        return new ParsedSportName
        {
            OriginalFileName = name,
            Extension = ext,
            CleanTitle = CleanTitleFromStem(stem),
            Category = category,
            League = league,
            HadCategoryTag = hadCategory,
            HadLeagueTag = hadLeague
        };
    }

    public static string CleanTitle(string fileName) => Parse(fileName).CleanTitle;

    public static string StripTags(string stem)
    {
        var cleaned = BracketTag.Replace(stem, match =>
        {
            var tag = match.Value;
            if (SportContract.TryParseCategoryTag(tag, out _)) return " ";
            if (SportContract.TryParseLeagueTag(tag, out _)) return " ";
            if (tag.StartsWith("[SPORT-", StringComparison.OrdinalIgnoreCase)) return " ";
            return match.Value;
        });
        return Collapse(cleaned);
    }

    public static string Build(string originalFileName, SportCategory category, SportLeague league)
    {
        var parsed = Parse(originalFileName);
        var title = SanitizeTitle(parsed.CleanTitle);
        if (string.IsNullOrWhiteSpace(title))
            title = "Untitled";

        var sb = new StringBuilder();
        sb.Append(SportContract.CategoryTag(category));
        var leagueTag = SportContract.LeagueTag(league);
        if (!string.IsNullOrEmpty(leagueTag))
        {
            sb.Append(' ');
            sb.Append(leagueTag);
        }
        sb.Append(' ');
        sb.Append(title);
        sb.Append(parsed.Extension);
        return sb.ToString();
    }

    public static string SanitizeTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        var chars = title.Trim().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(InvalidChars, chars[i]) >= 0)
                chars[i] = ' ';
        }
        return Collapse(new string(chars));
    }

    private static string CleanTitleFromStem(string stem) => SanitizeTitle(StripTags(stem));

    private static string Collapse(string value) => MultiSpace.Replace(value ?? "", " ").Trim();
}
