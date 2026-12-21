using System.Security.Cryptography;
using System.Text;

namespace Watermark.Core;

/// <summary>
/// Password-wrapped export of the owner key so it can be restored on another PC.
/// Layout: magic(8) | salt(16) | nonce(12) | ciphertext(32) | tag(16)
/// </summary>
public static class KeyFile
{
    public static readonly byte[] Magic = "SHWMKEY1"u8.ToArray();
    public const int SaltSize = 16;
    public const int Iterations = 210_000;
    public const string DefaultExtension = ".shwmkey";

    public static void Export(string path, byte[] key, string password)
    {
        if (key.Length != MarkCrypto.KeySize)
            throw new ArgumentException("Watermark key must be 32 bytes.", nameof(key));
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("A backup password is required.", nameof(password));

        var salt = new byte[SaltSize];
        RandomNumberGenerator.Fill(salt);
        var wrapKey = Derive(password, salt);
        var nonce = new byte[MarkCrypto.NonceSize];
        RandomNumberGenerator.Fill(nonce);
        var ciphertext = new byte[key.Length];
        var tag = new byte[MarkCrypto.TagSize];
        using (var gcm = new AesGcm(wrapKey, MarkCrypto.TagSize))
            gcm.Encrypt(nonce, key, ciphertext, tag, Magic);

        using var fs = File.Create(path);
        fs.Write(Magic);
        fs.Write(salt);
        fs.Write(nonce);
        fs.Write(ciphertext);
        fs.Write(tag);
    }

    public static byte[] Import(string path, string password)
    {
        var data = File.ReadAllBytes(path);
        var expected = Magic.Length + SaltSize + MarkCrypto.NonceSize + MarkCrypto.KeySize + MarkCrypto.TagSize;
        if (data.Length != expected || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new InvalidDataException("This is not a Shamm Watermark key file.");

        var salt = data.AsSpan(Magic.Length, SaltSize);
        var nonce = data.AsSpan(Magic.Length + SaltSize, MarkCrypto.NonceSize);
        var ciphertext = data.AsSpan(Magic.Length + SaltSize + MarkCrypto.NonceSize, MarkCrypto.KeySize);
        var tag = data.AsSpan(Magic.Length + SaltSize + MarkCrypto.NonceSize + MarkCrypto.KeySize, MarkCrypto.TagSize);
        var wrapKey = Derive(password, salt);
        var key = new byte[MarkCrypto.KeySize];
        try
        {
            using var gcm = new AesGcm(wrapKey, MarkCrypto.TagSize);
            gcm.Decrypt(nonce, ciphertext, tag, key, Magic);
        }
        catch (CryptographicException)
        {
            throw new CryptographicException("Wrong backup password, or the key file is damaged.");
        }

        return key;
    }

    private static byte[] Derive(string password, ReadOnlySpan<byte> salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            MarkCrypto.KeySize);
    }
}
