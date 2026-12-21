using XSeller.Models;
using XSeller.Services;
using Xunit;

namespace XSeller.Tests;

public class SearchMatchTests : IDisposable
{
    private readonly string _root;
    private readonly LibraryIndex _index;

    public SearchMatchTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "xseller-search-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);

        // Parent folder name is the only place "HolidayReel" appears for the inner file.
        var holiday = Path.Combine(_root, "HolidayReel");
        Directory.CreateDirectory(holiday);
        File.WriteAllText(Path.Combine(holiday, "clip-one.mp4"), "video");
        File.WriteAllText(Path.Combine(holiday, "notes.txt"), "notes");

        var other = Path.Combine(_root, "OtherStuff");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "HolidayReel-trailer.mp4"), "trailer");
        File.WriteAllText(Path.Combine(other, "poster.jpg"), "img");

        // Duplicate file names in two folders — both must remain findable by file name.
        Directory.CreateDirectory(Path.Combine(_root, "DupA"));
        Directory.CreateDirectory(Path.Combine(_root, "DupB"));
        File.WriteAllText(Path.Combine(_root, "DupA", "same-name.mp4"), "a");
        File.WriteAllText(Path.Combine(_root, "DupB", "same-name.mp4"), "b");

        _index = new LibraryIndex();
        Assert.True(_index.AddRootSync(_root));
    }

    public void Dispose()
    {
        _index.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private List<LibraryItem> Find(string query) =>
        _index.Search(query, null, SortColumn.Name, false, CancellationToken.None);

    [Fact]
    public void Parent_folder_name_does_not_return_files_inside_it()
    {
        var hits = Find("HolidayReel");
        Assert.DoesNotContain(hits, i => !i.IsFolder && i.Name == "clip-one.mp4");
        Assert.DoesNotContain(hits, i => !i.IsFolder && i.Name == "notes.txt");
        Assert.All(hits, i => Assert.Contains("holidayreel", i.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Searching_a_file_name_returns_that_file()
    {
        var hits = Find("clip-one");
        var file = Assert.Single(hits, i => !i.IsFolder);
        Assert.Equal("clip-one.mp4", file.Name);
        Assert.False(file.IsFolder);
        Assert.Equal("clip-one.mp4", Path.GetFileName(file.FilePath));
        Assert.DoesNotContain(file.Name, Path.DirectorySeparatorChar.ToString());
    }

    [Fact]
    public void Searching_a_folder_name_returns_that_folder()
    {
        var hits = Find("HolidayReel");
        var folder = Assert.Single(hits, i => i.IsFolder && i.Name == "HolidayReel");
        Assert.True(folder.IsFolder);
        Assert.Equal("Folder", folder.TypeLabel);
        Assert.Equal("HolidayReel", folder.Name);
        // The file whose own name contains the word still matches.
        Assert.Contains(hits, i => !i.IsFolder && i.Name == "HolidayReel-trailer.mp4");
    }

    [Fact]
    public void Duplicate_file_names_both_match_and_keep_distinct_paths()
    {
        var hits = Find("same-name.mp4").Where(i => !i.IsFolder).ToList();
        Assert.Equal(2, hits.Count);
        Assert.All(hits, i => Assert.Equal("same-name.mp4", i.Name));
        Assert.Equal(2, hits.Select(i => i.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Display_name_is_never_a_full_path()
    {
        foreach (var item in Find(""))
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Name));
            Assert.DoesNotContain(Path.DirectorySeparatorChar, item.Name);
            Assert.DoesNotContain(Path.AltDirectorySeparatorChar, item.Name);
            if (item.IsFolder) Assert.Equal("Folder", item.TypeLabel);
            else Assert.NotEqual("Folder", item.TypeLabel);
        }
    }
}
