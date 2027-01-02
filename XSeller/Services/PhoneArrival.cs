using System.IO;
using System.Text.Json;

namespace XSeller.Services;

/// <summary>
/// Cheap arrival check for encrypted drag and paste. Looks only in the folders
/// a shop copy or X Player import uses. Does not walk the phone.
/// </summary>
public static class PhoneArrival
{
    public sealed class Pending
    {
        public string Id { get; set; } = "";
        public string VideoId { get; set; } = "";
        public string Title { get; set; } = "";
        public string PhoneSerial { get; set; } = "";
        public string PhoneModel { get; set; } = "";
        public string? MtpId { get; set; }
        public string? AdbSerial { get; set; }
        public string FingerprintHex { get; set; } = "";
        public long VidSize { get; set; }
        public long KeySize { get; set; }
        public long MetaSize { get; set; }
        public string BaselineKeyHex { get; set; } = "";
        public string KeySha256 { get; set; } = "";
        public string StageDir { get; set; } = "";
        public DateTime StartedUtc { get; set; }
        public bool Counted { get; set; }
        public int TokenPrice { get; set; }
        public string DistributorCode { get; set; } = "";
        public int PriceTier { get; set; }
        public string? MetaPath { get; set; }
    }

    public static string StorePath => Path.Combine(FirstRunBootstrap.DocsRoot, "pending-arrivals.json");

    /// <summary>Folders checked on every poll. No recursive phone walk.</summary>
    public static readonly string[] LikelyFolders =
    [
        @"Download\XamaIncoming",
        @"Android\media\com.shammapps.xama\incoming",
        @"Android\media\com.shammapps.xama",
        @"Download",
        @"Movies",
        @"Documents",
    ];

    /// <summary>X Player 0.5.22 imports a finished package here. Often hidden from MTP, visible to adb.</summary>
    public const string ImportedFolder = @"Android\data\com.shammapps.xama\files\incoming";

    public static List<Pending> Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return [];
            return JsonSerializer.Deserialize<List<Pending>>(File.ReadAllText(StorePath)) ?? [];
        }
        catch { return []; }
    }

    public static void Save(List<Pending> items)
    {
        try
        {
            Directory.CreateDirectory(FirstRunBootstrap.DocsRoot);
            var keep = items.Where(i => !i.Counted && DateTime.UtcNow - i.StartedUtc < TimeSpan.FromDays(7)).ToList();
            File.WriteAllText(StorePath, JsonSerializer.Serialize(keep, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static (long Vid, long Key, long Meta) FromStage(string stageDir, string videoId)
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
        return (Size(".shammvid"), Size(".shammkey"), Size(".shammmeta"));
    }

    public static string ReadKeyHex(MtpService mtp, AdbService adb, Pending item)
    {
        foreach (var folder in LikelyFolders.Append(ImportedFolder))
        {
            var hex = TryReadKey(mtp, adb, item, folder);
            if (hex.Length > 0) return hex;
        }
        return "";
    }

    public static string Sha256File(string stageDir, string videoId)
    {
        try
        {
            var direct = Path.Combine(stageDir, videoId + ".shammkey");
            var path = File.Exists(direct)
                ? direct
                : Directory.EnumerateFiles(stageDir, videoId + ".shammkey", SearchOption.AllDirectories).FirstOrDefault();
            if (path == null) return "";
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        }
        catch { return ""; }
    }

    public static bool ReceiptMatches(MtpService mtp, AdbService adb, Pending item)
    {
        var json = ReadReceipts(mtp, adb, item);
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(item.KeySha256)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("receipts", out var list) || list.ValueKind != JsonValueKind.Array)
                return false;
            foreach (var row in list.EnumerateArray())
            {
                var id = row.TryGetProperty("videoId", out var v) ? v.GetString() : "";
                var hash = row.TryGetProperty("keySha256", out var h) ? h.GetString() : "";
                if (string.Equals(id, item.VideoId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(hash, item.KeySha256, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch { }
        return false;
    }

    public static bool Arrived(MtpService mtp, AdbService adb, Pending item)
    {
        if (ReceiptMatches(mtp, adb, item)) return true;
        foreach (var folder in LikelyFolders.Append(ImportedFolder))
        {
            if (PackageArrivedIn(mtp, adb, item, folder)) return true;
        }
        return false;
    }

    public static bool PackageArrivedIn(MtpService mtp, AdbService adb, Pending item, string folder)
    {
        if (!PackageIn(mtp, adb, item, folder)) return false;
        var key = TryReadKey(mtp, adb, item, folder);
        if (item.BaselineKeyHex.Length == 0) return true;
        return key.Length > 0 && !string.Equals(key, item.BaselineKeyHex, StringComparison.OrdinalIgnoreCase);
    }

    private static string ReadReceipts(MtpService mtp, AdbService adb, Pending item)
    {
        const string folder = @"Android\media\com.shammapps.xama";
        const string name = "xama-receipts.json";
        try
        {
            if (!string.IsNullOrWhiteSpace(item.MtpId) && mtp.IsReady(item.MtpId))
            {
                var bytes = mtp.TryReadSmallFile(item.MtpId, folder, name, 256 * 1024);
                if (bytes is { Length: > 0 }) return System.Text.Encoding.UTF8.GetString(bytes);
            }
        }
        catch { }
        try
        {
            if (!string.IsNullOrWhiteSpace(item.AdbSerial))
                return adb.Run($"-s {item.AdbSerial} shell cat \"/sdcard/Android/media/com.shammapps.xama/xama-receipts.json\"", 8_000);
        }
        catch { }
        return "";
    }

    private static bool PackageIn(MtpService mtp, AdbService adb, Pending item, string folder)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(item.MtpId) && mtp.IsReady(item.MtpId) &&
                mtp.PackageInFolder(item.MtpId, folder, item.VideoId, item.VidSize, item.KeySize, item.MetaSize))
                return true;
        }
        catch (Exception ex) { AdbService.Log("mtp arrival: " + ex.Message); }

        try
        {
            if (!string.IsNullOrWhiteSpace(item.AdbSerial) &&
                AdbPackageIn(adb, item.AdbSerial, folder, item))
                return true;
        }
        catch (Exception ex) { AdbService.Log("adb arrival: " + ex.Message); }
        return false;
    }

    private static string TryReadKey(MtpService mtp, AdbService adb, Pending item, string folder)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(item.MtpId) && mtp.IsReady(item.MtpId))
            {
                var bytes = mtp.TryReadSmallFile(item.MtpId, folder, item.VideoId + ".shammkey");
                if (bytes is { Length: > 0 }) return Convert.ToHexString(bytes);
            }
        }
        catch { }
        try
        {
            if (!string.IsNullOrWhiteSpace(item.AdbSerial))
            {
                var remote = "/sdcard/" + folder.Replace('\\', '/') + "/" + item.VideoId + ".shammkey";
                var text = adb.Run($"-s {item.AdbSerial} shell xxd -p \"{remote}\"", 8_000).Replace("\n", "").Replace("\r", "").Trim();
                if (text.Length >= 16 && text.All(Uri.IsHexDigit)) return text.ToUpperInvariant();
            }
        }
        catch { }
        return "";
    }

    private static bool AdbPackageIn(AdbService adb, string serial, string folder, Pending item)
    {
        var dir = "/sdcard/" + folder.Replace('\\', '/');
        return AdbSize(adb, serial, dir + "/" + item.VideoId + ".shammvid") == item.VidSize
            && AdbSize(adb, serial, dir + "/" + item.VideoId + ".shammkey") == item.KeySize
            && AdbSize(adb, serial, dir + "/" + item.VideoId + ".shammmeta") == item.MetaSize;
    }

    private static long AdbSize(AdbService adb, string serial, string remote)
    {
        var text = adb.Run($"-s {serial} shell stat -c %s \"{remote}\"", 8_000).Trim();
        return long.TryParse(text, out var n) ? n : -1;
    }
}
