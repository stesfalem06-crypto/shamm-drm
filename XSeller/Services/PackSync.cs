using System.IO;

namespace XSeller.Services;

/// <summary>
/// Manual shop action: copy the configured Trailers folder and Sport pack
/// (sport-pack.json + highlights/reels) to a connected phone.
/// Never runs on USB plug-in — only when the shopkeeper clicks Sync.
/// </summary>
public static class PackSync
{
    /// <summary>Plug-in / identity / feedback paths must never start a pack copy.</summary>
    public const bool AutoSyncOnPlugIn = PackCollect.AutoSyncOnPlugIn;

    public static readonly string[] TrailerPhoneDirs =
    [
        @"Android\media\com.shammapps.xama\trailers",
        @"Download\Xama\Trailers",
        @"Movies\Xama\Trailers",
    ];

    public static readonly string[] SportPhoneDirs =
    [
        @"Android\media\com.shammapps.xama\sport",
        @"Download\Xama\Sport",
    ];

    public static readonly string[] TrailerAdbDirs =
    [
        "/sdcard/Android/media/com.shammapps.xama/trailers",
        "/sdcard/Download/Xama/Trailers",
        "/sdcard/Movies/Xama/Trailers",
    ];

    public static readonly string[] SportAdbDirs =
    [
        "/sdcard/Android/media/com.shammapps.xama/sport",
        "/sdcard/Download/Xama/Sport",
    ];

    public static PackCollect.PackPlan BuildPlan(string? trailersDir, string? sportDir) =>
        PackCollect.BuildPlan(trailersDir, sportDir);

    public static string PhoneRelative(string packDir, string relativePath) =>
        packDir.TrimEnd('\\') + "\\" + relativePath.Replace('/', '\\');

    public sealed record SyncResult(int Phones, int FilesCopied, int Failed, string Message);

    public static SyncResult SyncToPhones(
        MtpService mtp, AdbService adb,
        IReadOnlyList<(string Model, string? MtpId, string? AdbSerial)> phones,
        PackCollect.PackPlan plan, Action<string>? progress = null)
    {
        if (phones.Count == 0)
            return new SyncResult(0, 0, 0, "No ready phone. Plug in, unlock, and choose File transfer.");
        if (plan.Trailers.Count == 0 && plan.Sport.Count == 0)
            return new SyncResult(0, 0, 0, "Nothing to copy. Put trailers in the Trailers folder and sport-pack.json plus highlights in the Sport folder.");

        var copied = 0;
        var failed = 0;
        var okPhones = 0;
        foreach (var phone in phones)
        {
            progress?.Invoke($"Syncing Trailers & Sport Pack to {phone.Model}…");
            var phoneOk = true;
            try
            {
                if (phone.MtpId != null && mtp.IsReady(phone.MtpId))
                {
                    copied += PushMtp(mtp, phone.MtpId, plan, ref failed);
                }
                else if (phone.AdbSerial != null && adb.IsReady(phone.AdbSerial))
                {
                    copied += PushAdb(adb, phone.AdbSerial, plan, ref failed);
                }
                else
                {
                    phoneOk = false;
                    failed++;
                }
            }
            catch (Exception ex)
            {
                phoneOk = false;
                failed++;
                AdbService.Log("pack sync: " + ex.Message);
            }
            if (phoneOk) okPhones++;
        }

        var msg = $"Synced Trailers & Sport Pack to {okPhones} phone(s): {copied} file copy(ies)"
                  + (failed > 0 ? $", {failed} failed" : "") + ".";
        return new SyncResult(okPhones, copied, failed, msg);
    }

    private static int PushMtp(MtpService mtp, string mtpId, PackCollect.PackPlan plan, ref int failed)
    {
        var counts = mtp.WithDevice(mtpId, (dev, root) =>
        {
            var trailers = UploadPack(dev, root, plan.Trailers, TrailerPhoneDirs, sport: false);
            var sport = UploadPack(dev, root, plan.Sport, SportPhoneDirs, sport: true);
            return (Copied: trailers.Copied + sport.Copied, Failed: trailers.Failed + sport.Failed);
        });
        failed += counts.Failed;
        return counts.Copied;
    }

    private static (int Copied, int Failed) UploadPack(MediaDevices.MediaDevice dev, string root, List<PackCollect.PackFile> files, string[] destDirs, bool sport)
    {
        var n = 0;
        var failed = 0;
        foreach (var file in files)
        {
            var wrote = false;
            foreach (var dest in destDirs)
            {
                try
                {
                    var download = dest.StartsWith(@"Download\", StringComparison.OrdinalIgnoreCase);
                    var remoteRel = sport ? PackCollect.SportRemoteRelative(file.RelativePath, download) : file.RelativePath;
                    var relDir = Path.GetDirectoryName(remoteRel) ?? "";
                    var remoteDir = string.IsNullOrEmpty(relDir)
                        ? root.TrimEnd('\\') + "\\" + dest
                        : root.TrimEnd('\\') + "\\" + dest + "\\" + relDir;
                    MtpService.Upload(dev, file.LocalPath, remoteDir, Path.GetFileName(file.LocalPath), null);
                    wrote = true;
                }
                catch (Exception ex)
                {
                    AdbService.Log($"pack MTP {dest}/{file.RelativePath}: {ex.Message}");
                }
            }
            if (wrote) n++;
            else failed++;
        }
        return (n, failed);
    }

    private static int PushAdb(AdbService adb, string serial, PackCollect.PackPlan plan, ref int failed)
    {
        var n = 0;
        n += PushAdbPack(adb, serial, plan.Trailers, TrailerAdbDirs, sport: false, ref failed);
        n += PushAdbPack(adb, serial, plan.Sport, SportAdbDirs, sport: true, ref failed);
        return n;
    }

    private static int PushAdbPack(AdbService adb, string serial, List<PackCollect.PackFile> files, string[] destDirs, bool sport, ref int failed)
    {
        var n = 0;
        foreach (var file in files)
        {
            var wrote = false;
            foreach (var dest in destDirs)
            {
                try
                {
                    var download = dest.Contains("/Download/", StringComparison.OrdinalIgnoreCase);
                    var remoteRel = sport ? PackCollect.SportRemoteRelative(file.RelativePath, download) : file.RelativePath;
                    var relUnix = remoteRel.Replace('\\', '/');
                    var remoteDir = dest.TrimEnd('/');
                    var slash = relUnix.LastIndexOf('/');
                    if (slash >= 0) remoteDir += "/" + relUnix[..slash];
                    adb.Run($"-s {serial} shell mkdir -p \"{remoteDir}\"");
                    adb.Run($"-s {serial} push \"{file.LocalPath}\" \"{remoteDir}/{Path.GetFileName(file.LocalPath)}\"");
                    wrote = true;
                }
                catch (Exception ex)
                {
                    AdbService.Log($"pack ADB {dest}/{file.RelativePath}: {ex.Message}");
                }
            }
            if (wrote) n++;
            else failed++;
        }
        return n;
    }
}
