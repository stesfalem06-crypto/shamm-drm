using System.IO;

namespace XSeller.Services;

/// <summary>
/// Confirms an encrypted drag or paste by finding the staged package on the
/// bound phone. Explorer often never reports that a plain copy finished, and
/// an accepted drop does not mean a large MTP copy has finished.
/// </summary>
public static class PhoneArrival
{
    public sealed record Expectation(string VideoId, long VidSize, long KeySize, long MetaSize);

    public static Expectation FromStage(string stageDir, string videoId)
    {
        long Size(string ext)
        {
            var direct = Path.Combine(stageDir, videoId + ext);
            if (File.Exists(direct)) return new FileInfo(direct).Length;
            try
            {
                var found = Directory.EnumerateFiles(stageDir, videoId + ext, SearchOption.AllDirectories).FirstOrDefault();
                return found != null ? new FileInfo(found).Length : -1;
            }
            catch { return -1; }
        }
        return new Expectation(videoId, Size(".shammvid"), Size(".shammkey"), Size(".shammmeta"));
    }

    /// <summary>True when vid, key, and meta are all present at the staged sizes.</summary>
    public static bool PackagePresent(MtpService mtp, AdbService adb, string? mtpId, string? adbSerial, Expectation expect)
    {
        if (expect.VidSize <= 0 || expect.KeySize <= 0 || expect.MetaSize <= 0) return false;
        try
        {
            if (!string.IsNullOrWhiteSpace(mtpId) && mtp.IsReady(mtpId) &&
                mtp.PackageMatches(mtpId, expect))
                return true;
        }
        catch (Exception ex) { AdbService.Log("mtp arrival check: " + ex.Message); }

        try
        {
            if (!string.IsNullOrWhiteSpace(adbSerial) && AdbPackageMatches(adb, adbSerial, expect))
                return true;
        }
        catch (Exception ex) { AdbService.Log("adb arrival check: " + ex.Message); }
        return false;
    }

    private static bool AdbPackageMatches(AdbService adb, string serial, Expectation expect)
    {
        // toybox find is available on shop phones. One query per poll.
        var name = expect.VideoId + ".shammvid";
        var listing = adb.Run($"-s {serial} shell find /sdcard /storage -name {name} -type f", 20_000);
        foreach (var line in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!line.EndsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
            var dir = line[..^name.Length].TrimEnd('/');
            if (AdbSize(adb, serial, line) != expect.VidSize) continue;
            if (AdbSize(adb, serial, dir + "/" + expect.VideoId + ".shammkey") != expect.KeySize) continue;
            if (AdbSize(adb, serial, dir + "/" + expect.VideoId + ".shammmeta") != expect.MetaSize) continue;
            return true;
        }
        return false;
    }

    private static long AdbSize(AdbService adb, string serial, string remote)
    {
        var text = adb.Run($"-s {serial} shell stat -c %s \"{remote}\"", 15_000).Trim();
        return long.TryParse(text, out var n) ? n : -1;
    }
}
