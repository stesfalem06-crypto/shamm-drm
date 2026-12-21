using System.IO;
using System.Security.Cryptography;
using Watermark.Core;

namespace Watermark.App;

internal sealed class LocalKeyStore
{
    private readonly string _path;

    public LocalKeyStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "owner.key.dpapi");
    }

    public bool Exists => File.Exists(_path);

    public byte[] LoadOrCreate(out bool created)
    {
        created = false;
        if (File.Exists(_path))
            return Unprotect(File.ReadAllBytes(_path));

        var key = MarkCrypto.GenerateKey();
        Save(key);
        created = true;
        return key;
    }

    public void Save(byte[] key)
    {
        var protectedBytes = ProtectedData.Protect(key, optionalEntropy: Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_path, protectedBytes);
    }

    public byte[] Load() => Unprotect(File.ReadAllBytes(_path));

    private static byte[] Unprotect(byte[] blob) =>
        ProtectedData.Unprotect(blob, optionalEntropy: Entropy, DataProtectionScope.CurrentUser);

    private static readonly byte[] Entropy = "9Multimedia.ShammWatermark.v1"u8.ToArray();
}
