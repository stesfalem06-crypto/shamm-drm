using XSportOrganizer.Core;
using Xunit;

namespace XSportOrganizer.Tests;

public class SportGuessAndPathTests
{
    [Theory]
    [InlineData("best reel of the week.mp4", SportCategory.Reels)]
    [InlineData("match shorts.mp4", SportCategory.Reels)]
    [InlineData("coach press conference.mp4", SportCategory.News)]
    [InlineData("player interview.mp4", SportCategory.News)]
    [InlineData("Arsenal vs Chelsea highlights.mp4", SportCategory.Highlights)]
    [InlineData("Liverpool goals.mp4", SportCategory.Highlights)]
    public void GuessesCategoryFromFileName(string fileName, SportCategory expected)
    {
        Assert.Equal(expected, SportGuess.GuessCategory(fileName));
    }

    [Fact]
    public void ExistingCategoryTagWinsOverKeywords()
    {
        Assert.Equal(SportCategory.News, SportGuess.GuessCategory("[SPORT-NEWS] Arsenal vs Chelsea highlights.mp4"));
    }

    [Theory]
    [InlineData("Arsenal vs Chelsea.mp4", SportLeague.PremierLeague)]
    [InlineData("Premier League title race.mp4", SportLeague.PremierLeague)]
    [InlineData("Real Madrid training.mp4", SportLeague.LaLiga)]
    [InlineData("Juventus vs Napoli.mp4", SportLeague.SerieA)]
    [InlineData("Bayern Munich goals.mp4", SportLeague.Bundesliga)]
    [InlineData("PSG highlights.mp4", SportLeague.Ligue1)]
    [InlineData("Al Ahly CAF final.mp4", SportLeague.CAF)]
    [InlineData("Champions League anthem.mp4", SportLeague.ChampionsLeague)]
    [InlineData("Brazil vs Argentina.mp4", SportLeague.International)]
    public void GuessesLeagueFromClubOrCompetition(string fileName, SportLeague expected)
    {
        Assert.Equal(expected, SportGuess.GuessLeague(fileName));
    }

    [Fact]
    public void ExistingLeagueTagWinsOverClubName()
    {
        Assert.Equal(SportLeague.LaLiga, SportGuess.GuessLeague("[SPORT-HL] [LALIGA] Arsenal friendly.mp4"));
    }

    [Fact]
    public void FolderPathHighlightsAndLeague()
    {
        Assert.Equal(
            Path.Combine("Sport", "Highlights", "Premier League"),
            SportPaths.RelativeFolder(SportCategory.Highlights, SportLeague.PremierLeague));
        Assert.Equal(
            Path.Combine("Sport", "Reels", "La Liga"),
            SportPaths.RelativeFolder(SportCategory.Reels, SportLeague.LaLiga));
        Assert.Equal(
            Path.Combine("Sport", "News", "CAF"),
            SportPaths.RelativeFolder(SportCategory.News, SportLeague.CAF));
    }

    [Fact]
    public void GeneralGoesDirectlyIntoCategoryFolder()
    {
        Assert.Equal(
            Path.Combine("Sport", "Highlights"),
            SportPaths.RelativeFolder(SportCategory.Highlights, SportLeague.General));
        Assert.Equal(
            Path.Combine("Sport", "Reels", "[SPORT-REEL] Skill.mp4"),
            SportPaths.PreviewRelativePath("Skill.mp4", SportCategory.Reels, SportLeague.General));
    }

    [Fact]
    public void OutputRootNamedSportIsNotNestedAgain()
    {
        var sport = Path.Combine(Path.GetTempPath(), "Sport");
        Assert.Equal(Path.GetFullPath(sport), SportPaths.ResolveSportRoot(sport));
        var parent = Path.Combine(Path.GetTempPath(), "Distribute");
        Assert.Equal(Path.GetFullPath(Path.Combine(parent, "Sport")), SportPaths.ResolveSportRoot(parent));
    }

    [Fact]
    public void DestinationPathUsesContractFoldersAndTags()
    {
        var root = Path.Combine(Path.GetTempPath(), "xsport-out");
        var dest = SportPaths.DestinationPath(root, "Arsenal vs Chelsea Extended Highlights.mp4",
            SportCategory.Highlights, SportLeague.PremierLeague);
        Assert.Equal(
            Path.GetFullPath(Path.Combine(root, "Sport", "Highlights", "Premier League",
                "[SPORT-HL] [PL] Arsenal vs Chelsea Extended Highlights.mp4")),
            dest);
    }
}
