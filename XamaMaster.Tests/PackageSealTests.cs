using System.Text;
using XamaMaster.Models;
using XamaMaster.Services;
using Xunit;

namespace XamaMaster.Tests;

public class PackageSealTests
{
    [Fact]
    public void Encryptor_signature_matches_the_public_check()
    {
        var pem = File.ReadAllText(Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "XamaMaster", "keys", "DEV-PLACEHOLDER-meta-signing.pem")));
        var meta = new VideoMetadata
        {
            VideoId = "abc",
            Title = "Episode One",
            DistributorCode = "D1",
            PriceTier = 1,
        };
        PackageSeal.Sign(meta, pem);
        Assert.Equal(1, meta.TokenPrice);
        Assert.True(PackageSeal.Verify(meta, PublicPem()));
        meta.PriceTier = 3;
        meta.TokenPrice = 3;
        Assert.False(PackageSeal.Verify(meta, PublicPem()));
    }

    private static string PublicPem() => """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEVoCJjPNg6vI6BYyC7pHKCkoix6/q
        5ZDQD1uG7MxvdsK9AFd0Bks1ar3s5aRPdM17lvlGqC3KGm7S+cVwThgv6w==
        -----END PUBLIC KEY-----
        """;
}
