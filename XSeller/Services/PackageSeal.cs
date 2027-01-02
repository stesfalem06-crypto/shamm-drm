using System.IO;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XSeller.Models;

namespace XSeller.Services;

/// <summary>Verifies signed billing fields. Embeds only the public key.</summary>
public static class PackageSeal
{
    public const string Format = "shamm-meta-v1";
    public const string UnassignedCode = "UNASSIGNED";
    public const string UnassignedLabel = "Unassigned (old package)";

    // Development public key matching XamaMaster/keys/DEV-PLACEHOLDER-meta-signing.pem.
    // Production builds replace this public key. The private key is never shipped in X Seller.
    public const string PublicKeyPem = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEVoCJjPNg6vI6BYyC7pHKCkoix6/q
        5ZDQD1uG7MxvdsK9AFd0Bks1ar3s5aRPdM17lvlGqC3KGm7S+cVwThgv6w==
        -----END PUBLIC KEY-----
        """;

    public static readonly (string Code, string Name)[] Distributors =
    [
        ("D1", "Yotam"),
        ("D2", "Samicent"),
        ("D3", "Bawi"),
        ("D4", "VTA"),
    ];

    private static readonly ConcurrentDictionary<string, SealResult> Cache = new(StringComparer.OrdinalIgnoreCase);

    public sealed record SealResult(bool Ok, bool Unsigned, string DistributorCode, int PriceTier, int TokenPrice, string Title, string VideoId, string? Error);

    public static string Label(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code == UnassignedCode) return UnassignedLabel;
        foreach (var d in Distributors)
            if (d.Code == code) return d.Name;
        return code;
    }

    public static string Canonical(VideoMetadata meta)
    {
        var sb = new StringBuilder();
        sb.Append(Format).Append('\n');
        sb.Append("VideoId=").Append(meta.VideoId ?? "").Append('\n');
        sb.Append("Title=").Append(meta.Title ?? "").Append('\n');
        sb.Append("DistributorCode=").Append(meta.DistributorCode ?? "").Append('\n');
        sb.Append("PriceTier=").Append(meta.PriceTier).Append('\n');
        sb.Append("TokenPrice=").Append(meta.TokenPrice).Append('\n');
        sb.Append("ContentType=").Append(meta.ContentType ?? "").Append('\n');
        return sb.ToString();
    }

    public static bool Verify(VideoMetadata meta)
    {
        if (string.IsNullOrWhiteSpace(meta.MetaSignature)) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(PublicKeyPem);
            return key.VerifyData(
                Encoding.UTF8.GetBytes(Canonical(meta)),
                Convert.FromBase64String(meta.MetaSignature),
                HashAlgorithmName.SHA256);
        }
        catch { return false; }
    }

    public static SealResult InspectFile(string metaPath, bool refuseUnsigned)
    {
        var info = new FileInfo(metaPath);
        var bytes = File.ReadAllBytes(metaPath);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var cacheKey = metaPath + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks + "|" + hash + "|" + refuseUnsigned;
        return Cache.GetOrAdd(cacheKey, _ => InspectBytes(bytes, refuseUnsigned));
    }

    public static SealResult InspectBytes(byte[] bytes, bool refuseUnsigned)
    {
        VideoMetadata? meta;
        try { meta = JsonSerializer.Deserialize<VideoMetadata>(bytes); }
        catch { return new SealResult(false, false, "", 0, 0, "", "", "This package metadata could not be read."); }
        if (meta == null || string.IsNullOrWhiteSpace(meta.VideoId))
            return new SealResult(false, false, "", 0, 0, "", "", "This package metadata could not be read.");

        var signed = !string.IsNullOrWhiteSpace(meta.MetaSignature) || !string.IsNullOrWhiteSpace(meta.DistributorCode) || meta.PriceTier != 0;
        if (!signed)
        {
            if (refuseUnsigned)
                return new SealResult(false, true, UnassignedCode, 0, meta.TokenPrice, meta.Title, meta.VideoId,
                    "Unsigned packages are refused by the shop setting.");
            return new SealResult(true, true, UnassignedCode, 0, meta.TokenPrice, meta.Title, meta.VideoId, null);
        }

        if (!Verify(meta) || meta.PriceTier is < 1 or > 3 || meta.TokenPrice != meta.PriceTier ||
            string.IsNullOrWhiteSpace(meta.DistributorCode))
        {
            return new SealResult(false, false, meta.DistributorCode ?? "", meta.PriceTier, meta.TokenPrice, meta.Title, meta.VideoId,
                "This package was changed after encryption. X Seller will not send or bill it.");
        }

        return new SealResult(true, false, meta.DistributorCode, meta.PriceTier, meta.TokenPrice, meta.Title, meta.VideoId, null);
    }
}
