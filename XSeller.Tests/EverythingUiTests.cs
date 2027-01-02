using XSeller.Models;
using XSeller.Services;
using Xunit;

namespace XSeller.Tests;

public class EverythingUiTests : IDisposable
{
    private readonly string _root;
    private readonly LibraryIndex _index;

    public EverythingUiTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "xseller-everything-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var holiday = Path.Combine(_root, "HolidayReel");
        Directory.CreateDirectory(holiday);
        File.WriteAllText(Path.Combine(holiday, "clip-one.mp4"), "video");
        File.WriteAllText(Path.Combine(_root, "CafeNoir.mp4"), "video");
        File.WriteAllText(Path.Combine(_root, "plain-notes.txt"), "notes");
        Directory.CreateDirectory(Path.Combine(_root, "Music"));
        File.WriteAllText(Path.Combine(_root, "Music", "song.mp3"), "audio");
        _index = new LibraryIndex();
        Assert.True(_index.AddRootSync(_root));
    }

    public void Dispose()
    {
        _index.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private List<LibraryItem> Find(string query, SearchOptions? opt = null) =>
        _index.Search(query, null, SortColumn.Name, false, CancellationToken.None, opt ?? SearchOptions.Default);

    [Fact]
    public void Match_path_is_off_by_default()
    {
        Assert.False(SearchOptions.Default.MatchPath);
        var hits = Find("HolidayReel");
        Assert.DoesNotContain(hits, i => !i.IsFolder && i.Name == "clip-one.mp4");
        Assert.Contains(hits, i => i.IsFolder && i.Name == "HolidayReel");
    }

    [Fact]
    public void Match_path_on_finds_files_inside_the_named_folder()
    {
        var opt = new SearchOptions { MatchPath = true };
        var hits = Find("HolidayReel", opt);
        Assert.Contains(hits, i => !i.IsFolder && i.Name == "clip-one.mp4");
    }

    [Fact]
    public void Match_case_and_whole_word_and_wildcard()
    {
        Assert.DoesNotContain(Find("CLIP-ONE", new SearchOptions { MatchCase = true }), i => i.Name == "clip-one.mp4");
        Assert.Contains(Find("clip-one", new SearchOptions { MatchCase = false }), i => i.Name == "clip-one.mp4");
        Assert.Contains(Find("*.mp4"), i => i.Name == "clip-one.mp4");
        Assert.DoesNotContain(Find("*.mp4"), i => i.Name == "plain-notes.txt");
        Assert.Contains(Find("clip", new SearchOptions { MatchWholeWord = false }), i => i.Name == "clip-one.mp4");
        Assert.DoesNotContain(Find("lip", new SearchOptions { MatchWholeWord = true }), i => i.Name == "clip-one.mp4");
        Assert.Contains(Find("clip-one", new SearchOptions { MatchWholeWord = true }), i => i.Name == "clip-one.mp4");
    }

    [Fact]
    public void Audio_files_are_classified()
    {
        var song = Assert.Single(Find("song.mp3"), i => !i.IsFolder);
        Assert.Equal(MediaKind.Audio, song.Kind);
    }

    [Fact]
    public void Index_cache_round_trip_restores_plain_rows()
    {
        _index.SaveCacheNow();
        Assert.True(File.Exists(LibraryIndex.CachePath));
        var again = new LibraryIndex();
        try
        {
            Assert.True(again.RegisterRootOnly(_root));
            var n = again.LoadCacheNow();
            Assert.True(n > 0);
            var hits = again.Search("clip-one", null, SortColumn.Name, false, CancellationToken.None);
            Assert.Contains(hits, i => i.Name == "clip-one.mp4");
        }
        finally { again.Dispose(); }
    }

    [Fact]
    public void Dashboard_starts_collapsed_and_remembers_toggle()
    {
        var path = UiSettings.StorePath;
        try { if (File.Exists(path)) File.Delete(path); } catch { }
        var fresh = UiSettings.Load();
        Assert.False(fresh.DashboardOpen);
        Assert.False(fresh.Search.MatchPath);
        fresh.DashboardOpen = true;
        fresh.Save();
        var loaded = UiSettings.Load();
        Assert.True(loaded.DashboardOpen);
        loaded.DashboardOpen = false;
        loaded.Save();
        Assert.False(UiSettings.Load().DashboardOpen);
    }

    [Fact]
    public void Pack_collect_lists_trailers_and_sport_pack_and_never_auto_syncs()
    {
        Assert.False(PackCollect.AutoSyncOnPlugIn);
        var trailers = Path.Combine(_root, "Trailers");
        var sport = Path.Combine(_root, "Sport");
        Directory.CreateDirectory(trailers);
        Directory.CreateDirectory(Path.Combine(sport, "highlights"));
        File.WriteAllText(Path.Combine(trailers, "coming-soon.mp4"), "t");
        File.WriteAllText(Path.Combine(trailers, "PUT_TRAILERS_HERE.txt"), "skip");
        File.WriteAllText(Path.Combine(sport, "sport-pack.json"), "{}");
        File.WriteAllText(Path.Combine(sport, "highlights", "goal.mp4"), "g");
        var plan = PackCollect.BuildPlan(trailers, sport);
        Assert.Single(plan.Trailers);
        Assert.Equal("coming-soon.mp4", plan.Trailers[0].RelativePath);
        Assert.Equal(2, plan.Sport.Count);
        Assert.Contains(plan.Sport, f => f.RelativePath == "sport-pack.json");
        Assert.Contains(plan.Sport, f => f.RelativePath.Replace('/', '\\') == @"highlights\goal.mp4");
        Assert.DoesNotContain("missing", plan.Summary);
        Assert.Equal(@"highlights\goal.mp4", PackCollect.SportRemoteRelative(@"highlights\goal.mp4", downloadFolder: false));
        Assert.Equal(@"Highlights\goal.mp4", PackCollect.SportRemoteRelative(@"highlights\goal.mp4", downloadFolder: true));
        Assert.Equal(@"Reels\clip.mp4", PackCollect.SportRemoteRelative(@"reels\clip.mp4", downloadFolder: true));
        Assert.Equal("sport-pack.json", PackCollect.SportRemoteRelative("sport-pack.json", downloadFolder: true));
    }
}
