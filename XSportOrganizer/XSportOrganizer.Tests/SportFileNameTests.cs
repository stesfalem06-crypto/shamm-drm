using XSportOrganizer.Core;
using Xunit;

namespace XSportOrganizer.Tests;

public class SportFileNameTests
{
    [Fact]
    public void BuildsCanonicalHighlightName()
    {
        var name = SportFileName.Build("Arsenal vs Chelsea Extended Highlights.mp4", SportCategory.Highlights, SportLeague.PremierLeague);
        Assert.Equal("[SPORT-HL] [PL] Arsenal vs Chelsea Extended Highlights.mp4", name);
    }

    [Fact]
    public void BuildsReelAndNewsNames()
    {
        Assert.Equal("[SPORT-REEL] [UCL] Vinicius skill.mp4",
            SportFileName.Build("Vinicius skill.mp4", SportCategory.Reels, SportLeague.ChampionsLeague));
        Assert.Equal("[SPORT-NEWS] [LALIGA] Real Madrid press conference.mkv",
            SportFileName.Build("Real Madrid press conference.mkv", SportCategory.News, SportLeague.LaLiga));
    }

    [Fact]
    public void GeneralLeagueOmitsLeagueTag()
    {
        var name = SportFileName.Build("Training montage.mp4", SportCategory.Reels, SportLeague.General);
        Assert.Equal("[SPORT-REEL] Training montage.mp4", name);
    }

    [Fact]
    public void NeverDoubleTagsAlreadyTaggedFile()
    {
        var once = SportFileName.Build("Arsenal vs Chelsea Extended Highlights.mp4", SportCategory.Highlights, SportLeague.PremierLeague);
        var twice = SportFileName.Build(once, SportCategory.Highlights, SportLeague.PremierLeague);
        Assert.Equal(once, twice);
        Assert.Equal(1, CountOccurrences(twice, "[SPORT-HL]"));
        Assert.Equal(1, CountOccurrences(twice, "[PL]"));
    }

    [Fact]
    public void RetaggingStripsPreviousCategoryAndLeagueTags()
    {
        var original = "[SPORT-HL] [PL] Arsenal vs Chelsea Extended Highlights.mp4";
        var retagged = SportFileName.Build(original, SportCategory.News, SportLeague.LaLiga);
        Assert.Equal("[SPORT-NEWS] [LALIGA] Arsenal vs Chelsea Extended Highlights.mp4", retagged);
        Assert.DoesNotContain("[SPORT-HL]", retagged);
        Assert.DoesNotContain("[PL]", retagged);
    }

    [Fact]
    public void CleanTitleStripsTagsAndKeepsReadableName()
    {
        Assert.Equal("Arsenal vs Chelsea Extended Highlights",
            SportFileName.CleanTitle("[SPORT-HL] [PL] Arsenal vs Chelsea Extended Highlights.mp4"));
        Assert.Equal("Mbappe interview",
            SportFileName.CleanTitle("[sport-news] [ligue1] Mbappe interview.mp4"));
    }

    [Fact]
    public void ParseDetectsExistingTags()
    {
        var parsed = SportFileName.Parse("[SPORT-REEL] [SERIEA] Lautaro goal.mp4");
        Assert.Equal(SportCategory.Reels, parsed.Category);
        Assert.Equal(SportLeague.SerieA, parsed.League);
        Assert.True(parsed.HadCategoryTag);
        Assert.True(parsed.HadLeagueTag);
        Assert.Equal("Lautaro goal", parsed.CleanTitle);
    }

    [Fact]
    public void UnknownSportTagIsStrippedOnRebuild()
    {
        var name = SportFileName.Build("[SPORT-OLD] Random clip.mp4", SportCategory.Highlights, SportLeague.General);
        Assert.Equal("[SPORT-HL] Random clip.mp4", name);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
    }
}
