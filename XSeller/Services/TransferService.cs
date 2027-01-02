using System.IO;
using XSeller.Models;

namespace XSeller.Services;

public class TransferService
{
    private readonly AdbService _adb;
    private readonly LedgerDatabase _ledger;
    internal static readonly object LedgerGate = new();

    public TransferService(AdbService adb, LedgerDatabase ledger)
    {
        _adb = adb;
        _ledger = ledger;
    }

    public bool SendEncrypted(VideoMetadata video, string shammvidPath, ConnectedDevice device)
    {
        if (device.State != "device")
            throw new InvalidOperationException("Phone is not authorized. Unlock it and tap Allow on the USB debugging prompt.");
        return SendEncryptedVia(video, shammvidPath,
            () => _adb.GetHardwareFingerprint(device.Serial),
            (local, remoteName) => _adb.PushToDevice(device.Serial, local, remoteName),
            device.Serial, device.Model,
            name => _adb.ProtectedFileSize(device.Serial, name),
            name => _adb.TryReadProtectedFile(device.Serial, name));
    }

    /// <summary>
    /// Transport-independent protected send (ADB or MTP). The crypto is unchanged:
    /// unwrap shop key → derive device key from SHA-256(androidId|abi) → wrap → push
    /// .shammvid/.shammkey/.shammmeta → ledger entry.
    /// </summary>
    public bool SendEncryptedVia(VideoMetadata video, string shammvidPath, Func<byte[]> fingerprintProvider,
        Action<string, string> push, string ledgerSerial, string ledgerModel,
        Func<string, long>? remoteSize = null, Func<string, byte[]?>? remoteKey = null)
    {
        var contentKey = new byte[NativeCrypto.KeyLen];
        try
        {
            if (string.IsNullOrWhiteSpace(video.WrappedContentKeyForShopsBase64))
                throw new InvalidOperationException("Missing shop key material for this package.");
            var wrappedShop = Convert.FromBase64String(video.WrappedContentKeyForShopsBase64);
            var distKey = DistributionKey.Current;
            var rc = NativeCrypto.shamm_unwrap_key(
                wrappedShop, (uint)wrappedShop.Length,
                distKey, NativeCrypto.KeyLen,
                contentKey, NativeCrypto.KeyLen);
            if (rc != 0) throw new InvalidOperationException("Could not unlock package for shops.");

            var fingerprint = fingerprintProvider();
            var targetHex = Convert.ToHexString(fingerprint).ToLowerInvariant();
            var localVid = File.Exists(shammvidPath) ? new FileInfo(shammvidPath).Length : -1;
            var onPhone = remoteSize != null && localVid > 0 &&
                          remoteSize(video.VideoId + ".shammvid") == localVid &&
                          TransferDedupe.KeyCoversPhone(remoteKey?.Invoke(video.VideoId + ".shammkey"), fingerprint);
            // Weekly pass (pricing) + family / pass multi-recipient .shammkey (docs/FAMILY_GROUP.md).
            var pass = Passes.Instance?.ActiveFor(targetHex);
            var memberList = FamilyGroups.Instance?.RecipientsFor(targetHex, ledgerModel)
                             ?? new List<(string DeviceIdHex, string Model)> { (targetHex, ledgerModel) };
            if (!memberList.Any(r => r.DeviceIdHex == targetHex))
                memberList = memberList.Append((targetHex, ledgerModel)).ToList();
            var recipFp = memberList.Select(r => (MultiRecipientKey.FingerprintFromHex(r.DeviceIdHex), r.DeviceIdHex)).ToList();
            var useV2 = memberList.Count > 1 || pass != null || FamilyGroups.Instance?.ForDevice(targetHex) != null;

            {
                var keyBytes = MultiRecipientKey.Build(contentKey, recipFp, forceV2: useV2);

                // Temp names are unique per send so parallel sends of the same package
                // to several phones never overwrite each other's device-bound key.
                var tmpTag = Guid.NewGuid().ToString("N");
                var keyFilePath = Path.Combine(Path.GetTempPath(), $"{video.VideoId}.{tmpTag}.shammkey");
                var metaFilePath = Path.Combine(Path.GetTempPath(), $"{video.VideoId}.{tmpTag}.shammmeta");
                File.WriteAllBytes(keyFilePath, keyBytes);
                File.WriteAllText(metaFilePath, System.Text.Json.JsonSerializer.Serialize(video));
                try
                {
                    if (!onPhone)
                        push(shammvidPath, $"{video.VideoId}.shammvid");
                    var existingKey = remoteKey?.Invoke(video.VideoId + ".shammkey");
                    if (!TransferDedupe.KeyCoversPhone(existingKey, fingerprint) ||
                        !SameRecipients(existingKey, recipFp))
                        push(keyFilePath, $"{video.VideoId}.shammkey");
                    // Public poster (unencrypted) before the meta, so Xama sees it when it picks up the package.
                    if (!onPhone)
                    {
                        var thumbPath = ResolvePoster(video, shammvidPath, tmpTag);
                        if (thumbPath != null)
                        {
                            try { push(thumbPath, $"{video.VideoId}.shammthumb"); }
                            catch (Exception ex) { AdbService.Log("poster push failed (non-fatal): " + ex.Message); }
                        }
                    }
                    if (!onPhone || remoteSize == null || remoteSize(video.VideoId + ".shammmeta") <= 0)
                        push(metaFilePath, $"{video.VideoId}.shammmeta"); // last: signals the package is complete
                }
                finally
                {
                    try { File.Delete(keyFilePath); } catch { }
                    try { File.Delete(metaFilePath); } catch { }
                    try { File.Delete(Path.Combine(Path.GetTempPath(), $"{video.VideoId}.{tmpTag}.shammthumb")); } catch { }
                }

                return RecordProtectedTransfer(
                    new LibraryItem
                    {
                        Id = video.VideoId,
                        Title = video.Title,
                        IsEncrypted = true,
                        TokenPrice = video.TokenPrice,
                        DistributorCode = video.DistributorCode,
                        PriceTier = video.PriceTier,
                        FilePath = shammvidPath,
                    },
                    ledgerSerial, ledgerModel, fingerprint);
            }
        }
        finally
        {
            NativeCrypto.shamm_wipe(contentKey, NativeCrypto.KeyLen);
        }
    }

    public static void RequireTrusted(LibraryItem item)
    {
        if (!item.IsEncrypted) return;
        if (!string.IsNullOrWhiteSpace(item.MetaError))
            throw new InvalidOperationException(item.MetaError);
        if (string.IsNullOrWhiteSpace(item.MetaPath) || !File.Exists(item.MetaPath)) return;
        var seal = PackageSeal.InspectFile(item.MetaPath, UiSettings.RefuseUnsignedPackages);
        if (!seal.Ok) throw new InvalidOperationException(seal.Error ?? "This package was changed after encryption. X Seller will not send or bill it.");
        item.DistributorCode = seal.DistributorCode;
        item.PriceTier = seal.PriceTier;
        item.TokenPrice = seal.TokenPrice;
        item.MetaError = null;
    }

    public bool AlreadyCounted(string videoId, string fingerprintHex) =>
        _ledger.AlreadyCounted(videoId, fingerprintHex);

    private static bool SameRecipients(byte[]? key, List<(byte[] Fingerprint, string DeviceIdHex)> recipients)
    {
        if (key == null) return false;
        foreach (var (fp, _) in recipients)
            if (!TransferDedupe.KeyCoversPhone(key, fp)) return false;
        return true;
    }

    /// <summary>Plain sale → ledger (attributed to the signed-in user; price from admin price settings).</summary>
    public void RecordPlainSale(LibraryItem item, string deviceSerial, string deviceModel)
    {
        try
        {
            lock (LedgerGate) _ledger.RecordTransfer(new LedgerEntry
            {
                VideoId = "plain:" + Path.GetFileName(item.FilePath),
                VideoTitle = item.Name,
                DeviceSerial = deviceSerial,
                DeviceModel = deviceModel,
                TokenPrice = Prices.PriceOf(item),
                SentAtUtc = DateTime.UtcNow,
                UserId = Session.UserId,
                UserName = Session.UserName,
                ShopId = Session.ShopId,
                Kind = "plain",
                Category = Prices.CategoryOf(item),
            });
        }
        catch (Exception ex) { AdbService.Log("record plain sale failed: " + ex.Message); }
    }

    /// <summary>&lt;VideoId&gt;.shammthumb next to the package, else a temp file from PosterBase64.</summary>
    private static string? ResolvePoster(VideoMetadata video, string shammvidPath, string tmpTag)
    {
        try
        {
            var side = Path.Combine(Path.GetDirectoryName(shammvidPath) ?? "", $"{video.VideoId}.shammthumb");
            if (File.Exists(side)) return side;
            if (string.IsNullOrWhiteSpace(video.PosterBase64)) return null;
            var tmp = Path.Combine(Path.GetTempPath(), $"{video.VideoId}.{tmpTag}.shammthumb");
            File.WriteAllBytes(tmp, Convert.FromBase64String(video.PosterBase64));
            return tmp;
        }
        catch { return null; }
    }

    /// <summary>Plain / open file → phone (Xama plain folder + Movies/Xama). No ledger charge.</summary>
    public void SendPlain(LibraryItem item, ConnectedDevice device)
    {
        if (device.State != "device")
            throw new InvalidOperationException("Phone is not authorized. Unlock it and tap Allow on the USB debugging prompt.");
        if (!File.Exists(item.FilePath))
            throw new FileNotFoundException("File missing", item.FilePath);
        var name = Path.GetFileName(item.FilePath);
        _adb.PushPlainToDevice(device.Serial, item.FilePath, name);
    }

    public void Send(LibraryItem item, ConnectedDevice device)
    {
        if (item.IsEncrypted)
        {
            var meta = item.ToMetadata() ?? throw new InvalidOperationException("Bad encrypted package.");
            SendEncrypted(meta, item.FilePath, device);
        }
        else
        {
            SendPlain(item, device);
        }
    }

    /// <summary>
    /// Write a device-bound package into <paramref name="destFolder"/> using the
    /// names X Player already reads. Does not touch the ledger; the caller records
    /// the transfer only after the copy, drag, or paste actually succeeds.
    /// </summary>
    public List<string> WriteBoundPackage(LibraryItem item, byte[] fingerprint, string destFolder, string ledgerModel)
    {
        RequireTrusted(item);
        var video = item.ToMetadata() ?? throw new InvalidOperationException("Bad encrypted package.");
        if (!File.Exists(item.FilePath))
            throw new FileNotFoundException("Encrypted file missing", item.FilePath);
        Directory.CreateDirectory(destFolder);

        var contentKey = new byte[NativeCrypto.KeyLen];
        try
        {
            if (string.IsNullOrWhiteSpace(video.WrappedContentKeyForShopsBase64))
                throw new InvalidOperationException("Missing shop key material for this package.");
            var wrappedShop = Convert.FromBase64String(video.WrappedContentKeyForShopsBase64);
            var distKey = DistributionKey.Current;
            var rc = NativeCrypto.shamm_unwrap_key(
                wrappedShop, (uint)wrappedShop.Length,
                distKey, NativeCrypto.KeyLen,
                contentKey, NativeCrypto.KeyLen);
            if (rc != 0) throw new InvalidOperationException("Could not unlock package for shops.");

            var targetHex = Convert.ToHexString(fingerprint).ToLowerInvariant();
            var pass = Passes.Instance?.ActiveFor(targetHex);
            var memberList = FamilyGroups.Instance?.RecipientsFor(targetHex, ledgerModel)
                             ?? new List<(string DeviceIdHex, string Model)> { (targetHex, ledgerModel) };
            if (!memberList.Any(r => r.DeviceIdHex == targetHex))
                memberList = memberList.Append((targetHex, ledgerModel)).ToList();
            var recipFp = memberList.Select(r => (MultiRecipientKey.FingerprintFromHex(r.DeviceIdHex), r.DeviceIdHex)).ToList();
            var useV2 = memberList.Count > 1 || pass != null || FamilyGroups.Instance?.ForDevice(targetHex) != null;
            var keyBytes = MultiRecipientKey.Build(contentKey, recipFp, forceV2: useV2);

            var written = new List<string>();
            var vidDest = Path.Combine(destFolder, video.VideoId + ".shammvid");
            var keyDest = Path.Combine(destFolder, video.VideoId + ".shammkey");
            var thumbDest = Path.Combine(destFolder, video.VideoId + ".shammthumb");
            var metaDest = Path.Combine(destFolder, video.VideoId + ".shammmeta");

            DropStaging.PlaceFile(item.FilePath, vidDest);
            written.Add(vidDest);
            File.WriteAllBytes(keyDest, keyBytes);
            written.Add(keyDest);

            var thumbSrc = Path.ChangeExtension(item.FilePath, ".shammthumb");
            if (File.Exists(thumbSrc))
            {
                DropStaging.PlaceFile(thumbSrc, thumbDest);
                written.Add(thumbDest);
            }
            else if (!string.IsNullOrWhiteSpace(video.PosterBase64))
            {
                try
                {
                    File.WriteAllBytes(thumbDest, Convert.FromBase64String(video.PosterBase64));
                    written.Add(thumbDest);
                }
                catch { /* poster is optional */ }
            }

            // Metadata last: X Player ignores a package until this file is present.
            File.WriteAllText(metaDest, System.Text.Json.JsonSerializer.Serialize(video));
            written.Add(metaDest);
            return written;
        }
        finally
        {
            NativeCrypto.shamm_wipe(contentKey, NativeCrypto.KeyLen);
        }
    }

    /// <summary>
    /// Record one successful encrypted transfer. Returns false when this phone
    /// fingerprint was already counted for this VideoId.
    /// </summary>
    public bool RecordProtectedTransfer(LibraryItem item, string ledgerSerial, string ledgerModel, byte[] fingerprint)
    {
        var videoId = item.Id;
        var title = item.Title;
        var price = item.TokenPrice;
        if (!string.IsNullOrWhiteSpace(item.MetaPath))
        {
            var seal = PackageSeal.InspectFile(item.MetaPath, UiSettings.RefuseUnsignedPackages);
            if (!seal.Ok) throw new InvalidOperationException(seal.Error ?? "This package was changed after encryption. X Seller will not send or bill it.");
            videoId = seal.VideoId;
            title = string.IsNullOrWhiteSpace(seal.Title) ? title : seal.Title;
            price = seal.TokenPrice;
            item.DistributorCode = seal.DistributorCode;
            item.PriceTier = seal.PriceTier;
            item.TokenPrice = seal.TokenPrice;
        }
        else if (item.ToMetadata() is { } video)
        {
            videoId = video.VideoId;
            title = video.Title;
            price = video.TokenPrice;
        }
        var targetHex = Convert.ToHexString(fingerprint).ToLowerInvariant();
        var pass = Passes.Instance?.ActiveFor(targetHex);
        var memberList = FamilyGroups.Instance?.RecipientsFor(targetHex, ledgerModel)
                         ?? new List<(string DeviceIdHex, string Model)> { (targetHex, ledgerModel) };
        lock (LedgerGate)
        {
            return _ledger.TryRecordProtected(new LedgerEntry
            {
                VideoId = videoId,
                VideoTitle = title,
                DeviceSerial = ledgerSerial,
                DeviceModel = pass != null ? $"{ledgerModel} · pass #{pass.Id}"
                    : (memberList.Count > 1 ? $"{ledgerModel} · family×{memberList.Count}" : ledgerModel),
                TokenPrice = pass == null ? price : 0,
                SentAtUtc = DateTime.UtcNow,
                UserId = Session.UserId,
                UserName = Session.UserName,
                ShopId = Session.ShopId,
                Kind = pass == null ? "protected" : "pass-use",
                Category = "protected",
                FingerprintHex = targetHex,
                DistributorCode = string.IsNullOrWhiteSpace(item.DistributorCode) ? PackageSeal.UnassignedCode : item.DistributorCode,
                PriceTier = item.PriceTier,
            });
        }
    }

    /// <summary>Copy any item to a USB drive / folder. Encrypted packages include .shammmeta.</summary>
    public void CopyToFolder(LibraryItem item, string destFolder)
    {
        Directory.CreateDirectory(destFolder);
        if (item.IsEncrypted)
        {
            var destVid = Path.Combine(destFolder, Path.GetFileName(item.FilePath));
            File.Copy(item.FilePath, destVid, true);
            if (!string.IsNullOrEmpty(item.MetaPath) && File.Exists(item.MetaPath))
                File.Copy(item.MetaPath, Path.Combine(destFolder, Path.GetFileName(item.MetaPath)), true);
            var thumb = Path.ChangeExtension(item.FilePath, ".shammthumb");
            if (File.Exists(thumb)) File.Copy(thumb, Path.Combine(destFolder, Path.GetFileName(thumb)), true);
        }
        else
        {
            File.Copy(item.FilePath, Path.Combine(destFolder, Path.GetFileName(item.FilePath)), true);
        }
    }
}
