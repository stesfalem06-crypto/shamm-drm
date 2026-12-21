using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Watermark.Core;

/// <summary>
/// AES-256-GCM envelope for the shop mark. The container stores only this
/// opaque blob; the shop name never appears in plaintext.
/// </summary>
public static class MarkCrypto
{
    public static readonly byte[] Magic = "SHWM"u8.ToArray();
    public const byte Version = 1;
    public const int KeySize = 32;
    public const int NonceSize = 12;
    public const int TagSize = 16;
    public const int HeaderSize = 12;

    private static readonly byte[] Aad = "SHWM1"u8.ToArray();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        WriteIndented = false
    };

    public static byte[] GenerateKey()
    {
        var key = new byte[KeySize];
        RandomNumberGenerator.Fill(key);
        return key;
    }

    public static string Fingerprint(byte[] key)
    {
        var hash = SHA256.HashData(key);
        return Convert.ToHexString(hash.AsSpan(0, 6));
    }

    public static byte[] Seal(byte[] key, MarkPayload payload)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(payload);
        if (key.Length != KeySize)
            throw new ArgumentException("Watermark key must be 32 bytes.", nameof(key));

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using (var gcm = new AesGcm(key, TagSize))
            gcm.Encrypt(nonce, plaintext, ciphertext, tag, Aad);

        var blob = new byte[NonceSize + ciphertext.Length + TagSize];
        Buffer.BlockCopy(nonce, 0, blob, 0, NonceSize);
        Buffer.BlockCopy(ciphertext, 0, blob, NonceSize, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, blob, NonceSize + ciphertext.Length, TagSize);

        var envelope = new byte[HeaderSize + blob.Length];
        Magic.CopyTo(envelope, 0);
        envelope[4] = Version;
        envelope[5] = 0;
        envelope[6] = 0;
        envelope[7] = 0;
        BitConverter.TryWriteBytes(envelope.AsSpan(8, 4), blob.Length);
        blob.CopyTo(envelope, HeaderSize);
        return envelope;
    }

    public static bool TryOpen(byte[] key, ReadOnlySpan<byte> envelope, out MarkPayload? payload, out string error)
    {
        payload = null;
        error = "";

        if (key.Length != KeySize)
        {
            error = "Watermark key must be 32 bytes.";
            return false;
        }

        if (envelope.Length < HeaderSize + NonceSize + TagSize)
        {
            error = "The hidden code is truncated.";
            return false;
        }

        if (!envelope[..4].SequenceEqual(Magic))
        {
            error = "The hidden code header is not recognized.";
            return false;
        }

        if (envelope[4] != Version)
        {
            error = "The hidden code version is not supported.";
            return false;
        }

        var blobLen = BitConverter.ToInt32(envelope.Slice(8, 4));
        if (blobLen < NonceSize + TagSize || HeaderSize + blobLen > envelope.Length)
        {
            error = "The hidden code length is invalid.";
            return false;
        }

        var blob = envelope.Slice(HeaderSize, blobLen);
        var nonce = blob[..NonceSize];
        var tag = blob[^TagSize..];
        var ciphertext = blob[NonceSize..^TagSize];
        var plaintext = new byte[ciphertext.Length];

        try
        {
            using var gcm = new AesGcm(key, TagSize);
            gcm.Decrypt(nonce, ciphertext, tag, plaintext, Aad);
        }
        catch (CryptographicException)
        {
            error = "The hidden code failed authentication. It may be damaged, or this PC has a different key.";
            return false;
        }

        try
        {
            payload = JsonSerializer.Deserialize<MarkPayload>(plaintext, JsonOptions);
        }
        catch (JsonException)
        {
            error = "The hidden code could not be parsed.";
            return false;
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.Shop))
        {
            error = "The hidden code did not contain a shop name.";
            payload = null;
            return false;
        }

        return true;
    }

    public static bool LooksLikeEnvelope(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize && data[..4].SequenceEqual(Magic);

    public static int EnvelopeLength(ReadOnlySpan<byte> data)
    {
        if (!LooksLikeEnvelope(data) || data.Length < HeaderSize)
            return -1;
        var blobLen = BitConverter.ToInt32(data.Slice(8, 4));
        if (blobLen < NonceSize + TagSize)
            return -1;
        var total = HeaderSize + blobLen;
        return total <= data.Length ? total : -1;
    }
}
