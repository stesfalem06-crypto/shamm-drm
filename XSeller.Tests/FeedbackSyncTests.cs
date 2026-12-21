using Microsoft.Data.Sqlite;
using XSeller.Services;
using Xunit;

namespace XSeller.Tests;

public class FeedbackSyncTests : IDisposable
{
    readonly string _db;

    public FeedbackSyncTests()
    {
        _db = Path.Combine(Path.GetTempPath(), "xseller-feedback-" + Guid.NewGuid().ToString("N") + ".db");
    }

    public void Dispose()
    {
        try { File.Delete(_db); } catch { }
        try { File.Delete(_db + "-wal"); } catch { }
        try { File.Delete(_db + "-shm"); } catch { }
    }

    const string PhoneJson = """
        {
          "format": "xama-feedback",
          "version": 1,
          "deviceId": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
          "model": "Pixel",
          "items": [
            {
              "videoId": "vid-1",
              "fileName": "movie.mp4",
              "title": "Movie One",
              "rating": 4,
              "ratedAtUtc": "2026-12-21T12:00:00Z",
              "comments": [
                { "id": "c1", "text": "Loved it", "createdAtUtc": "2026-12-21T12:01:00Z" }
              ]
            }
          ]
        }
        """;

    [Fact]
    public void ParsePhoneFileKeepsIdentity()
    {
        var doc = FeedbackFormat.ParsePhone(PhoneJson);
        Assert.NotNull(doc);
        Assert.Equal("xama-feedback", doc!.Format);
        Assert.Equal("vid-1", doc.Items[0].VideoId);
        Assert.Equal("movie.mp4", doc.Items[0].FileName);
        Assert.Equal(4, doc.Items[0].Rating);
        Assert.Equal("c1", doc.Items[0].Comments[0].Id);
    }

    [Fact]
    public void MissingOrUnknownFileIsIgnored()
    {
        Assert.Null(FeedbackFormat.ParsePhone(null));
        Assert.Null(FeedbackFormat.ParsePhone(""));
        Assert.Null(FeedbackFormat.ParsePhone("""{"format":"other","version":1}"""));
    }

    [Fact]
    public void RepeatedSyncDoesNotDuplicateCommentsOrRatings()
    {
        var store = new FeedbackStore(_db);
        var doc = FeedbackFormat.ParsePhone(PhoneJson)!;
        var first = store.MergePhone(doc);
        var second = store.MergePhone(doc);
        Assert.Equal(1, first.CommentsInserted);
        Assert.Equal(0, second.CommentsInserted);
        Assert.Equal(1, second.CommentsSkipped);
        Assert.Single(store.AllComments());
        Assert.Single(store.AllRatings());
        Assert.Equal(4, store.AllRatings()[0].Rating);
    }

    [Fact]
    public void NewerRatingReplacesOlderRating()
    {
        var store = new FeedbackStore(_db);
        store.MergePhone(FeedbackFormat.ParsePhone(PhoneJson)!);
        var newer = FeedbackFormat.ParsePhone(PhoneJson.Replace("\"rating\": 4", "\"rating\": 5")
            .Replace("2026-12-21T12:00:00Z", "2026-12-22T12:00:00Z"))!;
        store.MergePhone(newer);
        Assert.Single(store.AllRatings());
        Assert.Equal(5, store.AllRatings()[0].Rating);
    }

    [Fact]
    public void ShopExportRoundTrip()
    {
        var store = new FeedbackStore(_db);
        store.MergePhone(FeedbackFormat.ParsePhone(PhoneJson)!);
        var json = FeedbackFormat.ToJson(store.BuildExport("Corner Shop", "shop-1"));
        var parsed = FeedbackFormat.ParseShopExport(json);
        Assert.NotNull(parsed);
        Assert.Equal("xseller-feedback-export", parsed!.Format);
        Assert.Equal("Corner Shop", parsed.ShopName);
        Assert.Single(parsed.Ratings);
        Assert.Single(parsed.Comments);
    }
}
