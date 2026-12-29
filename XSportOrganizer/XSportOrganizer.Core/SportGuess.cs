namespace XSportOrganizer.Core;

public static class SportGuess
{
    private static readonly string[] NewsHints =
    [
        "news", "press", "interview", "conference", "preview", "transfer",
        "reaction", "analysis", "podcast", "breaking", "headline"
    ];

    private static readonly string[] ReelHints =
    [
        "reel", "reels", "shorts", "short", "tiktok", "vertical", "clip"
    ];

    private static readonly string[] HighlightHints =
    [
        "highlight", "highlights", "goals", "goal", "extended", "full match",
        "full-match", " vs ", " vs.", " v ", " versus "
    ];

    // Longer names first so "Manchester United" wins over a shorter token.
    private static readonly (string Needle, SportLeague League)[] LeagueHints =
    [
        ("premier league", SportLeague.PremierLeague),
        ("champions league", SportLeague.ChampionsLeague),
        ("la liga", SportLeague.LaLiga),
        ("laliga", SportLeague.LaLiga),
        ("serie a", SportLeague.SerieA),
        ("bundesliga", SportLeague.Bundesliga),
        ("ligue 1", SportLeague.Ligue1),
        ("ligue1", SportLeague.Ligue1),
        ("africa cup", SportLeague.CAF),
        ("afcon", SportLeague.CAF),
        ("caf champions", SportLeague.CAF),
        ("world cup", SportLeague.International),
        ("euro 202", SportLeague.International),
        ("nations league", SportLeague.International),
        ("international", SportLeague.International),
        ("manchester united", SportLeague.PremierLeague),
        ("manchester city", SportLeague.PremierLeague),
        ("tottenham", SportLeague.PremierLeague),
        ("newcastle", SportLeague.PremierLeague),
        ("nottingham", SportLeague.PremierLeague),
        ("west ham", SportLeague.PremierLeague),
        ("aston villa", SportLeague.PremierLeague),
        ("crystal palace", SportLeague.PremierLeague),
        ("wolves", SportLeague.PremierLeague),
        ("wolverhampton", SportLeague.PremierLeague),
        ("brighton", SportLeague.PremierLeague),
        ("fulham", SportLeague.PremierLeague),
        ("brentford", SportLeague.PremierLeague),
        ("everton", SportLeague.PremierLeague),
        ("leicester", SportLeague.PremierLeague),
        ("southampton", SportLeague.PremierLeague),
        ("ipswich", SportLeague.PremierLeague),
        ("bournemouth", SportLeague.PremierLeague),
        ("arsenal", SportLeague.PremierLeague),
        ("chelsea", SportLeague.PremierLeague),
        ("liverpool", SportLeague.PremierLeague),
        ("man utd", SportLeague.PremierLeague),
        ("man united", SportLeague.PremierLeague),
        ("man city", SportLeague.PremierLeague),
        ("spurs", SportLeague.PremierLeague),
        ("real madrid", SportLeague.LaLiga),
        ("barcelona", SportLeague.LaLiga),
        ("atletico madrid", SportLeague.LaLiga),
        ("atlético madrid", SportLeague.LaLiga),
        ("atletico", SportLeague.LaLiga),
        ("sevilla", SportLeague.LaLiga),
        ("valencia", SportLeague.LaLiga),
        ("villarreal", SportLeague.LaLiga),
        ("real sociedad", SportLeague.LaLiga),
        ("athletic bilbao", SportLeague.LaLiga),
        ("athletic club", SportLeague.LaLiga),
        ("betis", SportLeague.LaLiga),
        ("girona", SportLeague.LaLiga),
        ("osasuna", SportLeague.LaLiga),
        ("getafe", SportLeague.LaLiga),
        ("celta", SportLeague.LaLiga),
        ("mallorca", SportLeague.LaLiga),
        ("juventus", SportLeague.SerieA),
        ("inter milan", SportLeague.SerieA),
        ("ac milan", SportLeague.SerieA),
        ("internazionale", SportLeague.SerieA),
        ("napoli", SportLeague.SerieA),
        ("roma", SportLeague.SerieA),
        ("lazio", SportLeague.SerieA),
        ("atalanta", SportLeague.SerieA),
        ("fiorentina", SportLeague.SerieA),
        ("bologna", SportLeague.SerieA),
        ("torino", SportLeague.SerieA),
        ("udinese", SportLeague.SerieA),
        ("bayern", SportLeague.Bundesliga),
        ("dortmund", SportLeague.Bundesliga),
        ("leverkusen", SportLeague.Bundesliga),
        ("leipzig", SportLeague.Bundesliga),
        ("frankfurt", SportLeague.Bundesliga),
        ("wolfsburg", SportLeague.Bundesliga),
        ("gladbach", SportLeague.Bundesliga),
        ("stuttgart", SportLeague.Bundesliga),
        ("hoffenheim", SportLeague.Bundesliga),
        ("werder", SportLeague.Bundesliga),
        ("freiburg", SportLeague.Bundesliga),
        ("psg", SportLeague.Ligue1),
        ("paris saint", SportLeague.Ligue1),
        ("paris sg", SportLeague.Ligue1),
        ("marseille", SportLeague.Ligue1),
        ("lyon", SportLeague.Ligue1),
        ("monaco", SportLeague.Ligue1),
        ("lille", SportLeague.Ligue1),
        ("nice", SportLeague.Ligue1),
        ("rennes", SportLeague.Ligue1),
        ("lens", SportLeague.Ligue1),
        ("al ahly", SportLeague.CAF),
        ("zamalek", SportLeague.CAF),
        ("wydad", SportLeague.CAF),
        ("esperance", SportLeague.CAF),
        ("mamelodi", SportLeague.CAF),
        ("sundowns", SportLeague.CAF),
        ("tp mazembe", SportLeague.CAF),
        ("caf", SportLeague.CAF),
        ("england", SportLeague.International),
        ("brazil", SportLeague.International),
        ("argentina", SportLeague.International),
        ("france", SportLeague.International),
        ("germany", SportLeague.International),
        ("spain", SportLeague.International),
        ("portugal", SportLeague.International),
        ("italy", SportLeague.International),
        ("netherlands", SportLeague.International),
        ("belgium", SportLeague.International),
        ("croatia", SportLeague.International),
        ("morocco", SportLeague.International),
        ("senegal", SportLeague.International),
        ("nigeria", SportLeague.International),
        ("ghana", SportLeague.International),
        ("cameroon", SportLeague.International),
        ("egypt", SportLeague.International),
        ("algeria", SportLeague.International),
        ("tunisia", SportLeague.International),
        ("ivory coast", SportLeague.International),
        ("usa", SportLeague.International),
        ("mexico", SportLeague.International),
        ("japan", SportLeague.International),
        ("korea", SportLeague.International),
        ("ucl", SportLeague.ChampionsLeague),
        ("uefa", SportLeague.ChampionsLeague)
    ];

    public static SportCategory? GuessCategory(string fileName, string? pathHint = null)
    {
        var parsed = SportFileName.Parse(fileName);
        if (parsed.HadCategoryTag && parsed.Category is { } tagged)
            return tagged;

        var hay = Haystack(fileName, pathHint);
        if (ContainsAny(hay, NewsHints)) return SportCategory.News;
        if (ContainsAny(hay, ReelHints)) return SportCategory.Reels;
        if (ContainsAny(hay, HighlightHints) || hay.Contains(" vs")) return SportCategory.Highlights;
        if (SportContract.TryParseCategoryFolder(LastFolder(pathHint), out var fromFolder))
            return fromFolder;
        return null;
    }

    public static SportLeague? GuessLeague(string fileName, string? pathHint = null)
    {
        var parsed = SportFileName.Parse(fileName);
        if (parsed.HadLeagueTag)
            return parsed.League;

        var hay = Haystack(fileName, pathHint);
        foreach (var (needle, league) in LeagueHints)
        {
            if (ContainsNeedle(hay, needle))
                return league;
        }

        foreach (var folder in Folders(pathHint))
        {
            if (SportContract.TryParseLeagueFolder(folder, out var fromFolder))
                return fromFolder;
        }

        return null;
    }

    private static string Haystack(string fileName, string? pathHint)
    {
        var text = (Path.GetFileNameWithoutExtension(fileName) + " " + (pathHint ?? "")).ToLowerInvariant();
        return " " + text.Replace('_', ' ').Replace('-', ' ').Replace('.', ' ') + " ";
    }

    private static bool ContainsAny(string hay, string[] needles)
    {
        foreach (var needle in needles)
        {
            if (ContainsNeedle(hay, needle))
                return true;
        }
        return false;
    }

    private static bool ContainsNeedle(string hay, string needle)
    {
        if (needle.StartsWith(' ') || needle.EndsWith(' ') || needle.Contains("euro 202", StringComparison.Ordinal))
            return hay.Contains(needle, StringComparison.Ordinal);
        return hay.Contains(" " + needle + " ", StringComparison.Ordinal)
               || hay.Contains(" " + needle, StringComparison.Ordinal) && needle.Contains(' ');
    }

    private static string LastFolder(string? pathHint)
    {
        if (string.IsNullOrWhiteSpace(pathHint)) return "";
        try { return Path.GetFileName(pathHint.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)); }
        catch { return ""; }
    }

    private static IEnumerable<string> Folders(string? pathHint)
    {
        if (string.IsNullOrWhiteSpace(pathHint)) yield break;
        string[] parts;
        try { parts = pathHint.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { yield break; }
        foreach (var part in parts)
        {
            if (!string.IsNullOrWhiteSpace(part))
                yield return part;
        }
    }
}
