using System.IO;
using System.Security.Cryptography;
using System.Text;
using XamaMaster.Models;

namespace XamaMaster.Services;

/// <summary>
/// Signs billing fields in .shammmeta. This is separate from the unchanged
/// content-encryption and .shammkey wrapping.
/// </summary>
public static class PackageSeal
{
    public const string Format = "shamm-meta-v1";
    public const string DevKeyFileName = "DEV-PLACEHOLDER-meta-signing.pem";

    public static readonly (string Code, string Name)[] Distributors =
    [
        ("D1", "Yotam"),
        ("D2", "Samicent"),
        ("D3", "Bawi"),
        ("D4", "VTA"),
    ];

    public static string DistributorLabel(string code)
    {
        foreach (var d in Distributors)
            if (d.Code == code) return d.Code + " " + d.Name;
        return code;
    }

    public static string TierLabel(int tier) => tier switch
    {
        1 => "Episode – 1 Nakfa",
        2 => "Feature film – 2 Nakfa",
        3 => "Special – 3 Nakfa",
        _ => "Tier " + tier,
    };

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

    public static void Sign(VideoMetadata meta, string privateKeyPem)
    {
        if (meta.PriceTier is < 1 or > 3) throw new InvalidOperationException("Price tier must be 1, 2, or 3.");
        if (string.IsNullOrWhiteSpace(meta.DistributorCode)) throw new InvalidOperationException("Choose a distributor.");
        meta.TokenPrice = meta.PriceTier;
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        var sig = key.SignData(Encoding.UTF8.GetBytes(Canonical(meta)), HashAlgorithmName.SHA256);
        meta.MetaSignature = Convert.ToBase64String(sig);
        meta.MetaKeyId = "dev-placeholder";
    }

    public static bool Verify(VideoMetadata meta, string publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(meta.MetaSignature)) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            return key.VerifyData(
                Encoding.UTF8.GetBytes(Canonical(meta)),
                Convert.FromBase64String(meta.MetaSignature),
                HashAlgorithmName.SHA256);
        }
        catch { return false; }
    }

    /// <summary>
    /// Production key path, in order: SHAMM_META_SIGNING_KEY, then
    /// %ProgramData%\ShammMaster\meta-signing.pem, then the marked dev placeholder.
    /// </summary>
    public static string LoadPrivateKeyPem()
    {
        var env = Environment.GetEnvironmentVariable("SHAMM_META_SIGNING_KEY");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return File.ReadAllText(env);

        var programData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "ShammMaster", "meta-signing.pem");
        if (File.Exists(programData)) return File.ReadAllText(programData);

        foreach (var dir in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(Environment.ProcessPath) ?? "" })
        {
            var beside = Path.Combine(dir, DevKeyFileName);
            if (File.Exists(beside)) return File.ReadAllText(beside);
            var nested = Path.Combine(dir, "keys", DevKeyFileName);
            if (File.Exists(nested)) return File.ReadAllText(nested);
        }

        throw new InvalidOperationException(
            "No meta signing key. Set SHAMM_META_SIGNING_KEY or place meta-signing.pem in %ProgramData%\\ShammMaster.");
    }
}
