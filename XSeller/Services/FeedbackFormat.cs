using System.Text.Json;
using System.Text.Json.Serialization;

namespace XSeller.Services;

/// <summary>Phone ratings/comments file (docs/FEEDBACK.md). No WPF / MTP dependency so tests can compile it.</summary>
public static class FeedbackFormat
{
    public const string PhoneFormat = "xama-feedback";
    public const string ShopFormat = "xseller-feedback-export";
    public const int Version = 1;
    public const string FileName = "xama-feedback.json";
    public const string FileNameDot = ".xama-feedback.json";

    public static readonly string[] PhoneCandidates =
    [
        @"Android\media\com.shammapps.xama\xama-feedback.json",
        @"Download\Xama\xama-feedback.json",
        @"Download\Xama\.xama-feedback.json",
    ];

    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public sealed class PhoneComment
    {
        public string Id { get; set; } = "";
        public string Text { get; set; } = "";
        public string CreatedAtUtc { get; set; } = "";
    }

    public sealed class PhoneItem
    {
        public string VideoId { get; set; } = "";
        public string FileName { get; set; } = "";
        public string Title { get; set; } = "";
        public int Rating { get; set; }
        public string RatedAtUtc { get; set; } = "";
        public bool Liked { get; set; }
        public bool Favorite { get; set; }
        public List<PhoneComment> Comments { get; set; } = new();
    }

    public sealed class PhoneFile
    {
        public string Format { get; set; } = PhoneFormat;
        public int Version { get; set; } = FeedbackFormat.Version;
        public string DeviceId { get; set; } = "";
        public string Model { get; set; } = "";
        public string Manufacturer { get; set; } = "";
        public string App { get; set; } = "xama";
        public string AppVersion { get; set; } = "";
        public string UpdatedAtUtc { get; set; } = "";
        public List<PhoneItem> Items { get; set; } = new();
    }

    public sealed class ShopRating
    {
        public string DeviceId { get; set; } = "";
        public string DeviceModel { get; set; } = "";
        public string VideoId { get; set; } = "";
        public string FileName { get; set; } = "";
        public string Title { get; set; } = "";
        public int Rating { get; set; }
        public string RatedAtUtc { get; set; } = "";
        public bool Liked { get; set; }
        public bool Favorite { get; set; }
        public string SyncedAtUtc { get; set; } = "";
    }

    public sealed class ShopComment
    {
        public string DeviceId { get; set; } = "";
        public string DeviceModel { get; set; } = "";
        public string VideoId { get; set; } = "";
        public string FileName { get; set; } = "";
        public string Title { get; set; } = "";
        public string CommentId { get; set; } = "";
        public string Text { get; set; } = "";
        public string CreatedAtUtc { get; set; } = "";
        public string SyncedAtUtc { get; set; } = "";
    }

    public sealed class ShopExport
    {
        public string Format { get; set; } = ShopFormat;
        public int Version { get; set; } = FeedbackFormat.Version;
        public string ShopName { get; set; } = "";
        public string ShopId { get; set; } = "";
        public string ExportedAtUtc { get; set; } = "";
        public List<ShopRating> Ratings { get; set; } = new();
        public List<ShopComment> Comments { get; set; } = new();
    }

    public static PhoneFile? ParsePhone(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var doc = JsonSerializer.Deserialize<PhoneFile>(json.TrimStart('\uFEFF'), JsonOpts);
            if (doc == null) return null;
            if (!string.IsNullOrWhiteSpace(doc.Format) &&
                !string.Equals(doc.Format, PhoneFormat, StringComparison.OrdinalIgnoreCase))
                return null;
            if (doc.Version > Version) return null;
            doc.Format = PhoneFormat;
            if (doc.Version <= 0) doc.Version = Version;
            doc.Items = doc.Items.Select(Sanitize).Where(i => i != null).Cast<PhoneItem>().ToList();
            return doc;
        }
        catch
        {
            return null;
        }
    }

    public static ShopExport? ParseShopExport(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var doc = JsonSerializer.Deserialize<ShopExport>(json.TrimStart('\uFEFF'), JsonOpts);
            if (doc == null) return null;
            if (!string.IsNullOrWhiteSpace(doc.Format) &&
                !string.Equals(doc.Format, ShopFormat, StringComparison.OrdinalIgnoreCase))
                return null;
            if (doc.Version > Version) return null;
            doc.Format = ShopFormat;
            if (doc.Version <= 0) doc.Version = Version;
            return doc;
        }
        catch
        {
            return null;
        }
    }

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, JsonOpts);

    static PhoneItem? Sanitize(PhoneItem item)
    {
        var id = (item.VideoId ?? "").Trim();
        if (id.Length == 0) return null;
        item.VideoId = id;
        item.FileName = (item.FileName ?? "").Trim();
        item.Title = (item.Title ?? "").Trim();
        item.Rating = Math.Clamp(item.Rating, 0, 5);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var comments = new List<PhoneComment>();
        foreach (var c in item.Comments ?? new List<PhoneComment>())
        {
            var cid = (c.Id ?? "").Trim();
            var text = (c.Text ?? "").Trim();
            if (cid.Length == 0 || text.Length == 0) continue;
            if (text.Length > 1000) text = text[..1000];
            if (!seen.Add(cid)) continue;
            comments.Add(new PhoneComment { Id = cid, Text = text, CreatedAtUtc = c.CreatedAtUtc ?? "" });
        }
        item.Comments = comments;
        return item;
    }
}
