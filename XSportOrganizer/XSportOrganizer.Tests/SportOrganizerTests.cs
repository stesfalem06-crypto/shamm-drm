using XSportOrganizer.Core;
using Xunit;

namespace XSportOrganizer.Tests;

public class SportOrganizerTests : IDisposable
{
    private readonly string _root;
    private readonly string _source;
    private readonly string _output;

    public SportOrganizerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "xsport-org-" + Guid.NewGuid().ToString("N"));
        _source = Path.Combine(_root, "in");
        _output = Path.Combine(_root, "out");
        Directory.CreateDirectory(_source);
        Directory.CreateDirectory(_output);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void CopyPlacesTaggedFileAndKeepsOriginal()
    {
        var src = WriteVideo("Arsenal vs Chelsea Extended Highlights.mp4", "one");
        var result = SportOrganizer.Run(
        [
            new OrganizeRequest
            {
                SourcePath = src,
                Category = SportCategory.Highlights,
                League = SportLeague.PremierLeague
            }
        ], _output, OrganizeMode.Copy);

        Assert.Equal(1, result.Succeeded);
        Assert.True(File.Exists(src));
        var dest = Path.Combine(_output, "Sport", "Highlights", "Premier League",
            "[SPORT-HL] [PL] Arsenal vs Chelsea Extended Highlights.mp4");
        Assert.True(File.Exists(dest));
        Assert.Equal("one", File.ReadAllText(dest));
    }

    [Fact]
    public void MoveRelocatesFileAndRemovesOriginal()
    {
        var src = WriteVideo("skill reel.mp4", "reel");
        var result = SportOrganizer.Run(
        [
            new OrganizeRequest
            {
                SourcePath = src,
                Category = SportCategory.Reels,
                League = SportLeague.General
            }
        ], _output, OrganizeMode.Move);

        Assert.Equal("moved", result.Items[0].Status);
        Assert.False(File.Exists(src));
        var dest = Path.Combine(_output, "Sport", "Reels", "[SPORT-REEL] skill reel.mp4");
        Assert.True(File.Exists(dest));
    }

    [Fact]
    public void CollisionNeverOverwritesExistingFile()
    {
        var first = WriteVideo("same title.mp4", "first");
        SportOrganizer.Run(
        [
            new OrganizeRequest { SourcePath = first, Category = SportCategory.News, League = SportLeague.CAF }
        ], _output, OrganizeMode.Copy);

        var otherDir = Path.Combine(_root, "in2");
        Directory.CreateDirectory(otherDir);
        var second = Path.Combine(otherDir, "same title.mp4");
        File.WriteAllText(second, "second");

        var result = SportOrganizer.Run(
        [
            new OrganizeRequest { SourcePath = second, Category = SportCategory.News, League = SportLeague.CAF }
        ], _output, OrganizeMode.Copy);

        Assert.True(result.Items[0].CollisionRenamed);
        var original = Path.Combine(_output, "Sport", "News", "CAF", "[SPORT-NEWS] [CAF] same title.mp4");
        var renamed = Path.Combine(_output, "Sport", "News", "CAF", "[SPORT-NEWS] [CAF] same title (2).mp4");
        Assert.Equal("first", File.ReadAllText(original));
        Assert.Equal("second", File.ReadAllText(renamed));
    }

    [Fact]
    public void UndoCopyDeletesDestinationAndLeavesSource()
    {
        var src = WriteVideo("undo-copy.mp4", "payload");
        var result = SportOrganizer.Run(
        [
            new OrganizeRequest { SourcePath = src, Category = SportCategory.Highlights, League = SportLeague.International }
        ], _output, OrganizeMode.Copy);

        SportOrganizer.Undo(result.UndoLog);
        Assert.True(File.Exists(src));
        Assert.False(File.Exists(result.Items[0].DestinationPath));
    }

    [Fact]
    public void UndoMoveRestoresOriginalPath()
    {
        var src = WriteVideo("undo-move.mp4", "payload");
        var result = SportOrganizer.Run(
        [
            new OrganizeRequest { SourcePath = src, Category = SportCategory.Reels, League = SportLeague.Ligue1 }
        ], _output, OrganizeMode.Move);

        SportOrganizer.Undo(result.UndoLog);
        Assert.True(File.Exists(src));
        Assert.Equal("payload", File.ReadAllText(src));
        Assert.False(File.Exists(result.Items[0].DestinationPath));
    }

    [Fact]
    public void AlreadyOrganizedFileIsSkipped()
    {
        var destDir = Path.Combine(_output, "Sport", "Highlights", "Premier League");
        Directory.CreateDirectory(destDir);
        var dest = Path.Combine(destDir, "[SPORT-HL] [PL] Already done.mp4");
        File.WriteAllText(dest, "done");

        var result = SportOrganizer.Run(
        [
            new OrganizeRequest { SourcePath = dest, Category = SportCategory.Highlights, League = SportLeague.PremierLeague }
        ], _output, OrganizeMode.Move);

        Assert.Equal("skipped-already", result.Items[0].Status);
        Assert.True(File.Exists(dest));
    }

    [Fact]
    public void VideoScanCollectsSupportedFilesFromFolders()
    {
        WriteVideo("a.mp4", "a");
        WriteVideo("b.MKV", "b");
        File.WriteAllText(Path.Combine(_source, "notes.txt"), "nope");
        var nested = Path.Combine(_source, "nested");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "c.webm"), "c");

        var found = VideoScan.Collect([_source]);
        Assert.Equal(3, found.Count);
        Assert.All(found, path => Assert.True(SportContract.IsVideoFile(path)));
    }

    [Fact]
    public void InspectorFlagsMistaggedFileAndCleanFixesIt()
    {
        var sport = Path.Combine(_output, "Sport", "Highlights");
        Directory.CreateDirectory(sport);
        var messy = Path.Combine(sport, "Arsenal vs Chelsea.mp4");
        File.WriteAllText(messy, "hl");

        var rows = SportInspector.Scan(_output);
        Assert.Single(rows);
        Assert.True(rows[0].NeedsClean);

        var cleaned = SportInspector.Clean(_output);
        Assert.Equal(1, cleaned.Succeeded);
        var expected = Path.Combine(_output, "Sport", "Highlights", "Premier League",
            "[SPORT-HL] [PL] Arsenal vs Chelsea.mp4");
        Assert.True(File.Exists(expected));
        Assert.False(File.Exists(messy));
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var path = Path.Combine(_root, "settings.json");
        SettingsStore.Save(new AppSettings { OutputRoot = _output, Mode = "Move" }, path);
        var loaded = SettingsStore.Load(path);
        Assert.Equal(_output, loaded.OutputRoot);
        Assert.Equal(OrganizeMode.Move, loaded.OrganizeMode);
    }

    private string WriteVideo(string name, string content)
    {
        var path = Path.Combine(_source, name);
        File.WriteAllText(path, content);
        return path;
    }
}
