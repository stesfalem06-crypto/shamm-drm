using System.Text;
using System.Text.Json;
using XSeller.Models;
using XSeller.Services;
using Xunit;

namespace XSeller.Tests;

public class PackageBillingTests
{
    private static string PrivatePem => File.ReadAllText(Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "XamaMaster", "keys", "DEV-PLACEHOLDER-meta-signing.pem")));

    private static VideoMetadata Signed(string title = "Film", string distributor = "D2", int tier = 2)
    {
        var meta = new VideoMetadata
        {
            VideoId = "vid-1",
            Title = title,
            DistributorCode = distributor,
            PriceTier = tier,
            TokenPrice = tier,
        };
        using var key = System.Security.Cryptography.ECDsa.Create();
        key.ImportFromPem(PrivatePem);
        var canonical = PackageSeal.Canonical(meta);
        meta.MetaSignature = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(canonical), System.Security.Cryptography.HashAlgorithmName.SHA256));
        return meta;
    }

    [Fact]
    public void Signed_package_verifies()
    {
        var meta = Signed();
        Assert.True(PackageSeal.Verify(meta));
        var result = PackageSeal.InspectBytes(JsonSerializer.SerializeToUtf8Bytes(meta), refuseUnsigned: false);
        Assert.True(result.Ok);
        Assert.Equal("D2", result.DistributorCode);
        Assert.Equal(2, result.TokenPrice);
    }

    [Fact]
    public void Tampered_price_or_distributor_is_rejected()
    {
        var price = Signed();
        price.TokenPrice = 1;
        price.PriceTier = 1;
        Assert.False(PackageSeal.InspectBytes(JsonSerializer.SerializeToUtf8Bytes(price), false).Ok);

        var dist = Signed();
        dist.DistributorCode = "D4";
        var rejected = PackageSeal.InspectBytes(JsonSerializer.SerializeToUtf8Bytes(dist), false);
        Assert.False(rejected.Ok);
        Assert.Contains("changed after encryption", rejected.Error);
    }

    [Fact]
    public void Unsigned_old_package_is_unassigned_unless_refused()
    {
        var meta = new VideoMetadata { VideoId = "old", Title = "Old", TokenPrice = 4 };
        var open = PackageSeal.InspectBytes(JsonSerializer.SerializeToUtf8Bytes(meta), false);
        Assert.True(open.Ok);
        Assert.True(open.Unsigned);
        Assert.Equal(PackageSeal.UnassignedCode, open.DistributorCode);
        Assert.Equal(4, open.TokenPrice);

        var refused = PackageSeal.InspectBytes(JsonSerializer.SerializeToUtf8Bytes(meta), true);
        Assert.False(refused.Ok);
    }

    [Fact]
    public void Per_distributor_totals_include_unassigned()
    {
        var today = DateTime.Today;
        var report = DistributorBilling.Summarize(
        [
            new("a", "Episode", "D1", 1, today, "protected"),
            new("a", "Episode", "D1", 1, today, "protected"),
            new("b", "Film", "D2", 2, today.AddDays(-1), "protected"),
            new("c", "Old", "", 5, today, "protected"),
            new("plain", "Skip", "D1", 9, today, "plain"),
        ], today);

        var yotam = report.Distributors.Single(d => d.Code == "D1");
        Assert.Equal(2, yotam.Total);
        Assert.Equal(2, yotam.Today);
        Assert.Equal(2, yotam.Nakfa);
        Assert.Equal(2, yotam.Movies.Single().Transfers);

        var old = report.Distributors.Single(d => d.Code == PackageSeal.UnassignedCode);
        Assert.Equal(PackageSeal.UnassignedLabel, old.Name);
        Assert.Equal(5, old.Nakfa);
        Assert.Equal(4, report.Total);
        Assert.Equal(9, report.Nakfa);
    }

    [Fact]
    public void Dedupe_still_counts_a_signed_movie_once()
    {
        var dir = Path.Combine(Path.GetTempPath(), "xseller-bill-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var dedupe = new TransferDedupe(Path.Combine(dir, "ledger.db"));
            const string phone = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            Assert.True(dedupe.TryClaim("vid-1", phone));
            Assert.False(dedupe.TryClaim("vid-1", phone));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
