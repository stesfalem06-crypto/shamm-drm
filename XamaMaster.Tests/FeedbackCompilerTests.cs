using XamaMaster.Services;
using Xunit;

namespace XamaMaster.Tests;

public class FeedbackCompilerTests
{
    static string Shop(string shop, string device, int rating, string commentId, string text) => $$"""
        {
          "format": "xseller-feedback-export",
          "version": 1,
          "shopName": "{{shop}}",
          "shopId": "{{shop}}",
          "ratings": [
            { "deviceId": "{{device}}", "videoId": "vid-1", "title": "Movie One", "fileName": "movie.mp4", "rating": {{rating}}, "ratedAtUtc": "2026-12-21T12:00:00Z" }
          ],
          "comments": [
            { "deviceId": "{{device}}", "videoId": "vid-1", "title": "Movie One", "commentId": "{{commentId}}", "text": "{{text}}", "createdAtUtc": "2026-12-21T12:01:00Z" }
          ]
        }
        """;

    [Fact]
    public void CompilesAverageAndDedupesRepeatedImports()
    {
        var c = new FeedbackCompiler();
        c.ImportShopJson(Shop("shop-a", "phone-1", 4, "c1", "Good"));
        c.ImportShopJson(Shop("shop-a", "phone-1", 4, "c1", "Good"));
        c.ImportShopJson(Shop("shop-b", "phone-2", 5, "c2", "Great"));
        var movies = c.Compile();
        Assert.Single(movies);
        Assert.Equal(2, movies[0].RatingCount);
        Assert.Equal(4.5, movies[0].AverageRating);
        Assert.Equal(2, movies[0].CommentCount);
    }

    [Fact]
    public void ProducerFileIsVersionedAndCanBeFilteredToOneMovie()
    {
        var c = new FeedbackCompiler();
        c.ImportShopJson(Shop("shop-a", "phone-1", 3, "c1", "Ok"));
        var all = c.BuildProducerFile();
        Assert.Equal("shamm-producer-feedback", all.Format);
        Assert.Equal(1, all.Version);
        Assert.Single(all.Movies);
        var one = c.BuildProducerFile("vid-1");
        Assert.Single(one.Movies);
        var none = c.BuildProducerFile("missing");
        Assert.Empty(none.Movies);
        var parsed = FeedbackCompiler.ParseProducerFile(
            System.Text.Json.JsonSerializer.Serialize(all, new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            }));
        Assert.NotNull(parsed);
        Assert.Equal(3, parsed!.Movies[0].AverageRating);
    }
}
