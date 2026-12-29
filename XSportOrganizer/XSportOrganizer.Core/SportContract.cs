namespace XSportOrganizer.Core;

/// <summary>
/// Shared filename and folder contract with X Player 0.5.20.
/// Tags and folder names must stay byte-for-byte compatible with the player.
/// </summary>
public enum SportCategory
{
    Highlights,
    Reels,
    News
}

public enum SportLeague
{
    General,
    PremierLeague,
    ChampionsLeague,
    LaLiga,
    SerieA,
    Bundesliga,
    Ligue1,
    CAF,
    International
}

public static class SportContract
{
    public const string HighlightsTag = "[SPORT-HL]";
    public const string ReelsTag = "[SPORT-REEL]";
    public const string NewsTag = "[SPORT-NEWS]";

    public const string PremierLeagueTag = "[PL]";
    public const string ChampionsLeagueTag = "[UCL]";
    public const string LaLigaTag = "[LALIGA]";
    public const string SerieATag = "[SERIEA]";
    public const string BundesligaTag = "[BUNDESLIGA]";
    public const string Ligue1Tag = "[LIGUE1]";
    public const string CafTag = "[CAF]";
    public const string InternationalTag = "[INTL]";

    public static readonly string[] VideoExtensions =
        [".mp4", ".mkv", ".mov", ".webm", ".avi", ".m4v"];

    public static readonly SportCategory[] Categories =
        [SportCategory.Highlights, SportCategory.Reels, SportCategory.News];

    public static readonly SportLeague[] Leagues =
    [
        SportLeague.PremierLeague,
        SportLeague.ChampionsLeague,
        SportLeague.LaLiga,
        SportLeague.SerieA,
        SportLeague.Bundesliga,
        SportLeague.Ligue1,
        SportLeague.CAF,
        SportLeague.International,
        SportLeague.General
    ];

    public static readonly string[] CategoryTags = [HighlightsTag, ReelsTag, NewsTag];

    public static readonly string[] LeagueTags =
    [
        PremierLeagueTag, ChampionsLeagueTag, LaLigaTag, SerieATag,
        BundesligaTag, Ligue1Tag, CafTag, InternationalTag
    ];

    public static string CategoryTag(SportCategory category) => category switch
    {
        SportCategory.Highlights => HighlightsTag,
        SportCategory.Reels => ReelsTag,
        SportCategory.News => NewsTag,
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    public static string CategoryFolder(SportCategory category) => category switch
    {
        SportCategory.Highlights => "Highlights",
        SportCategory.Reels => "Reels",
        SportCategory.News => "News",
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    public static string CategoryLabel(SportCategory category) => CategoryFolder(category);

    public static string? LeagueTag(SportLeague league) => league switch
    {
        SportLeague.General => null,
        SportLeague.PremierLeague => PremierLeagueTag,
        SportLeague.ChampionsLeague => ChampionsLeagueTag,
        SportLeague.LaLiga => LaLigaTag,
        SportLeague.SerieA => SerieATag,
        SportLeague.Bundesliga => BundesligaTag,
        SportLeague.Ligue1 => Ligue1Tag,
        SportLeague.CAF => CafTag,
        SportLeague.International => InternationalTag,
        _ => throw new ArgumentOutOfRangeException(nameof(league))
    };

    public static string LeagueFolder(SportLeague league) => league switch
    {
        SportLeague.General => "General",
        SportLeague.PremierLeague => "Premier League",
        SportLeague.ChampionsLeague => "Champions League",
        SportLeague.LaLiga => "La Liga",
        SportLeague.SerieA => "Serie A",
        SportLeague.Bundesliga => "Bundesliga",
        SportLeague.Ligue1 => "Ligue 1",
        SportLeague.CAF => "CAF",
        SportLeague.International => "International",
        _ => throw new ArgumentOutOfRangeException(nameof(league))
    };

    public static string LeagueLabel(SportLeague league) =>
        league == SportLeague.General ? "General" : LeagueFolder(league);

    public static bool TryParseCategoryTag(string tag, out SportCategory category)
    {
        if (tag.Equals(HighlightsTag, StringComparison.OrdinalIgnoreCase))
        {
            category = SportCategory.Highlights;
            return true;
        }
        if (tag.Equals(ReelsTag, StringComparison.OrdinalIgnoreCase))
        {
            category = SportCategory.Reels;
            return true;
        }
        if (tag.Equals(NewsTag, StringComparison.OrdinalIgnoreCase))
        {
            category = SportCategory.News;
            return true;
        }
        category = default;
        return false;
    }

    public static bool TryParseLeagueTag(string tag, out SportLeague league)
    {
        if (tag.Equals(PremierLeagueTag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.PremierLeague; return true; }
        if (tag.Equals(ChampionsLeagueTag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.ChampionsLeague; return true; }
        if (tag.Equals(LaLigaTag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.LaLiga; return true; }
        if (tag.Equals(SerieATag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.SerieA; return true; }
        if (tag.Equals(BundesligaTag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.Bundesliga; return true; }
        if (tag.Equals(Ligue1Tag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.Ligue1; return true; }
        if (tag.Equals(CafTag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.CAF; return true; }
        if (tag.Equals(InternationalTag, StringComparison.OrdinalIgnoreCase)) { league = SportLeague.International; return true; }
        league = SportLeague.General;
        return false;
    }

    public static bool TryParseCategoryFolder(string name, out SportCategory category)
    {
        if (name.Equals("Highlights", StringComparison.OrdinalIgnoreCase)) { category = SportCategory.Highlights; return true; }
        if (name.Equals("Reels", StringComparison.OrdinalIgnoreCase)) { category = SportCategory.Reels; return true; }
        if (name.Equals("News", StringComparison.OrdinalIgnoreCase)) { category = SportCategory.News; return true; }
        category = default;
        return false;
    }

    public static bool TryParseLeagueFolder(string name, out SportLeague league)
    {
        foreach (var candidate in Leagues)
        {
            if (candidate == SportLeague.General) continue;
            if (name.Equals(LeagueFolder(candidate), StringComparison.OrdinalIgnoreCase))
            {
                league = candidate;
                return true;
            }
        }
        league = SportLeague.General;
        return false;
    }

    public static bool IsVideoFile(string path)
    {
        var ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return false;
        foreach (var known in VideoExtensions)
        {
            if (ext.Equals(known, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
