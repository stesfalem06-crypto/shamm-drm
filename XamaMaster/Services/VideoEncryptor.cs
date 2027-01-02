using System.IO;
using System.Text.Json;
using XamaMaster.Models;

namespace XamaMaster.Services;

public class VideoEncryptor
{
    private const int ChunkSize = 4 * 1024 * 1024; // 4MB - balances memory use vs. I/O calls

    /// <summary>
    /// Encrypts sourcePath into two files next to it in outputDir:
    ///   {videoId}.shammvid   - the encrypted video body (AES-256-CTR)
    ///   {videoId}.shammmeta  - JSON metadata (title, price, IV, wrapped key, optional PosterBase64)
    ///   {videoId}.shammthumb - optional public 320x180 JPEG poster (unencrypted)
    /// Returns the metadata so the caller (MainWindow) can add it to the
    /// on-screen library list and the local catalog database.
    /// </summary>
    public VideoMetadata EncryptVideo(string sourcePath, string title, int tokenPrice, string outputDir, bool isVertical)
        => EncryptFile(sourcePath, title, tokenPrice, outputDir, isVertical, contentType: null, distributorCode: "", priceTier: 0);

    public VideoMetadata EncryptVideo(string sourcePath, string title, string distributorCode, int priceTier, string outputDir, bool isVertical)
        => EncryptFile(sourcePath, title, priceTier, outputDir, isVertical, contentType: null, distributorCode, priceTier);

    /// <summary>
    /// PDF documents use exactly the same package and crypto as videos; only
    /// ContentType = "pdf" in the .shammmeta differs (and the poster is page 1).
    /// </summary>
    public VideoMetadata EncryptPdf(string sourcePath, string title, int tokenPrice, string outputDir)
        => EncryptFile(sourcePath, title, tokenPrice, outputDir, isVertical: false, contentType: "pdf", distributorCode: "", priceTier: 0);

    public VideoMetadata EncryptPdf(string sourcePath, string title, string distributorCode, int priceTier, string outputDir)
        => EncryptFile(sourcePath, title, priceTier, outputDir, isVertical: false, contentType: "pdf", distributorCode, priceTier);

    public static bool IsPdfPath(string path) =>
        string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);

    private VideoMetadata EncryptFile(string sourcePath, string title, int tokenPrice, string outputDir, bool isVertical, string? contentType, string distributorCode, int priceTier)
    {
        var meta = new VideoMetadata
        {
            OriginalFileName = Path.GetFileName(sourcePath),
            Title = title,
            TokenPrice = tokenPrice,
            DistributorCode = distributorCode,
            PriceTier = priceTier,
            OriginalSizeBytes = new FileInfo(sourcePath).Length,
            IsVertical = isVertical,
            ContentType = contentType,
        };

        // 0. Public poster from the plain source (before encryption). Optional: never blocks encryption.
        var poster = contentType == "pdf" ? PdfPoster.Grab(sourcePath) : PosterGrabber.Grab(sourcePath);
        if (poster != null)
        {
            meta.PosterBase64 = Convert.ToBase64String(poster);
            try { File.WriteAllBytes(Path.Combine(outputDir, $"{meta.VideoId}.shammthumb"), poster); } catch { }
        }

        // 1. Fresh random content key + IV for this video only.
        var contentKey = new byte[NativeCrypto.KeyLen];
        var rc = NativeCrypto.shamm_generate_key(contentKey, NativeCrypto.KeyLen);
        if (rc != 0) throw new InvalidOperationException($"Key generation failed ({rc})");

        var iv = new byte[NativeCrypto.IvLen];
        System.Security.Cryptography.RandomNumberGenerator.Fill(iv);
        meta.IvBase64 = Convert.ToBase64String(iv);

        // 2. Encrypt the file body, chunk by chunk, so a multi-GB video
        //    never needs to sit fully in memory at once.
        var outVideoPath = Path.Combine(outputDir, $"{meta.VideoId}.shammvid");
        using (var input = File.OpenRead(sourcePath))
        using (var output = File.Create(outVideoPath))
        {
            var buffer = new byte[ChunkSize];
            ulong offset = 0;
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                var chunk = read == buffer.Length ? buffer : buffer[..read];
                var cryptRc = NativeCrypto.shamm_ctr_crypt(
                    contentKey, NativeCrypto.KeyLen, iv, NativeCrypto.IvLen,
                    offset, chunk, (uint)chunk.Length);
                if (cryptRc != 0) throw new InvalidOperationException($"Encryption failed at offset {offset} ({cryptRc})");

                output.Write(chunk, 0, chunk.Length);
                offset += (ulong)chunk.Length;
            }
        }

        // 3. Wrap the content key with the shop distribution key so X Seller
        //    can read it later (see DistributionKey.cs for why).
        var wrapped = new byte[NativeCrypto.WrappedKeyLen];
        var wrapRc = NativeCrypto.shamm_wrap_key(
            contentKey, NativeCrypto.KeyLen,
            DistributionKey.Current, NativeCrypto.KeyLen,
            wrapped, NativeCrypto.WrappedKeyLen);
        if (wrapRc != 0) throw new InvalidOperationException($"Key wrap failed ({wrapRc})");
        meta.WrappedContentKeyForShopsBase64 = Convert.ToBase64String(wrapped);

        // 4. Content key has done its job for this run - wipe it from memory.
        NativeCrypto.shamm_wipe(contentKey, NativeCrypto.KeyLen);

        // 5. Sign billing fields, then save metadata alongside the encrypted body.
        if (priceTier > 0) PackageSeal.Sign(meta, PackageSeal.LoadPrivateKeyPem());
        var metaPath = Path.Combine(outputDir, $"{meta.VideoId}.shammmeta");
        File.WriteAllText(metaPath, JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }));

        return meta;
    }
}
