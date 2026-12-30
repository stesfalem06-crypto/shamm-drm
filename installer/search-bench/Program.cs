using System.Diagnostics;
using XSeller.Models;
using XSeller.Services;

const int n = 500_000;
var items = new LibraryItem[n];
for (var i = 0; i < n; i++)
{
    var name = $"Holiday movie {i:D6} café.mp4";
    var path = $@"D:\Media\Shop\Folder{i % 200}\{name}";
    items[i] = new LibraryItem
    {
        FilePath = path,
        Title = name,
        SearchBlob = LibraryNameBlob(path),
    };
}

var query = SearchQuery.Parse("movie 0123", SearchOptions.Default);
var warm = 0;
for (var i = 0; i < n; i++) if (query.Matches(items[i])) warm++;

// Before: fold and lowercase every name on every query, which is what made the old scan slow.
var before = Time(() =>
{
    var hits = 0;
    var tokens = new[] { "movie", "0123" };
    for (var i = 0; i < n; i++)
    {
        var hay = SearchQuery.FoldDiacritics(items[i].Name.ToLowerInvariant());
        var ok = true;
        foreach (var t in tokens)
            if (hay.IndexOf(t, StringComparison.Ordinal) < 0) { ok = false; break; }
        if (ok) hits++;
    }
    return hits;
});

var after = Time(() =>
{
    var hits = 0;
    var q = SearchQuery.Parse("movie 0123", SearchOptions.Default);
    for (var i = 0; i < n; i++) if (q.Matches(items[i])) hits++;
    return hits;
});

var parallel = Time(() =>
{
    var hits = 0;
    var q = SearchQuery.Parse("movie 0123", SearchOptions.Default);
    Parallel.For(0, n, i => { if (q.Matches(items[i])) Interlocked.Increment(ref hits); });
    return hits;
});

Console.WriteLine($"items={n}");
Console.WriteLine($"before_ms={before.ms:F1} hits={before.hits}");
Console.WriteLine($"after_serial_ms={after.ms:F1} hits={after.hits}");
Console.WriteLine($"after_parallel_ms={parallel.ms:F1} hits={parallel.hits}");

static (double ms, int hits) Time(Func<int> f)
{
    f();
    var best = double.MaxValue;
    var hits = 0;
    for (var i = 0; i < 5; i++)
    {
        var sw = Stopwatch.StartNew();
        hits = f();
        sw.Stop();
        if (sw.Elapsed.TotalMilliseconds < best) best = sw.Elapsed.TotalMilliseconds;
    }
    return (best, hits);
}

static string LibraryNameBlob(string path)
{
    var name = Path.GetFileName(path);
    return SearchQuery.FoldDiacritics(name.ToLowerInvariant());
}
