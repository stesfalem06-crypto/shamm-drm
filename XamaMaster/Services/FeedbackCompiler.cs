using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace XamaMaster.Services;

/// <summary>
/// Compiles shop rating/comment exports and writes producer feedback files.
/// Formats: docs/FEEDBACK.md. No WPF dependency so unit tests can compile this file.
/// </summary>
public sealed class FeedbackCompiler
{
    public const string ShopFormat = "xseller-feedback-export";
    public const string ProducerFormat = "shamm-producer-feedback";
    public const int Version = 1;

    static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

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

    public sealed class ShopExport
    {
        public string Format { get; set; } = ShopFormat;
        public int Version { get; set; } = FeedbackCompiler.Version;
        public string ShopName { get; set; } = "";
        public string ShopId { get; set; } = "";
        public string ExportedAtUtc { get; set; } = "";
        public List<ShopRating> Ratings { get; set; } = new();
        public List<ShopComment> Comments { get; set; } = new();
    }

    public sealed class ProducerComment
    {
        public string ShopName { get; set; } = "";
        public string ShopId { get; set; } = "";
        public string DeviceId { get; set; } = "";
        public string CommentId { get; set; } = "";
        public string Text { get; set; } = "";
        public string CreatedAtUtc { get; set; } = "";
    }

    public sealed class ProducerRating
    {
        public string ShopName { get; set; } = "";
        public string ShopId { get; set; } = "";
        public string DeviceId { get; set; } = "";
        public int Rating { get; set; }
        public string RatedAtUtc { get; set; } = "";
    }

    public sealed class ProducerMovie
    {
        public string VideoId { get; set; } = "";
        public string Title { get; set; } = "";
        public string FileName { get; set; } = "";
        public double AverageRating { get; set; }
        public int RatingCount { get; set; }
        public int CommentCount { get; set; }
        public List<ProducerRating> Ratings { get; set; } = new();
        public List<ProducerComment> Comments { get; set; } = new();
    }

    public sealed class ProducerFile
    {
        public string Format { get; set; } = ProducerFormat;
        public int Version { get; set; } = FeedbackCompiler.Version;
        public string ExportedAtUtc { get; set; } = "";
        public string CompiledBy { get; set; } = "Shamm Master";
        public List<ProducerMovie> Movies { get; set; } = new();
    }

    readonly List<(string ShopKey, string ShopName, string ShopId, ShopRating Rating)> _ratings = new();
    readonly List<(string ShopKey, string ShopName, string ShopId, ShopComment Comment)> _comments = new();
    readonly HashSet<string> _ratingKeys = new(StringComparer.Ordinal);
    readonly HashSet<string> _commentKeys = new(StringComparer.Ordinal);

    public int ShopFilesImported { get; private set; }
    public int RatingCount => _ratings.Count;
    public int CommentCount => _comments.Count;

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
            return doc;
        }
        catch { return null; }
    }

    public static ProducerFile? ParseProducerFile(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var doc = JsonSerializer.Deserialize<ProducerFile>(json.TrimStart('\uFEFF'), JsonOpts);
            if (doc == null) return null;
            if (!string.IsNullOrWhiteSpace(doc.Format) &&
                !string.Equals(doc.Format, ProducerFormat, StringComparison.OrdinalIgnoreCase))
                return null;
            return doc;
        }
        catch { return null; }
    }

    public int ImportShopJson(string json)
    {
        var doc = ParseShopExport(json) ?? throw new InvalidDataException("This is not an X Seller ratings export.");
        return Import(doc);
    }

    public int ImportShopFile(string path) => ImportShopJson(File.ReadAllText(path));

    public int Import(ShopExport doc)
    {
        var shopId = (doc.ShopId ?? "").Trim();
        var shopName = string.IsNullOrWhiteSpace(doc.ShopName) ? "Shop" : doc.ShopName.Trim();
        var shopKey = string.IsNullOrWhiteSpace(shopId) ? shopName : shopId;
        var added = 0;
        foreach (var r in doc.Ratings ?? new List<ShopRating>())
        {
            if (r.Rating <= 0) continue;
            var videoId = (r.VideoId ?? "").Trim();
            var deviceId = (r.DeviceId ?? "").Trim();
            if (videoId.Length == 0 || deviceId.Length == 0) continue;
            var key = shopKey + "\u001f" + deviceId + "\u001f" + videoId;
            if (!_ratingKeys.Add(key))
            {
                var idx = _ratings.FindIndex(x => x.ShopKey == shopKey && x.Rating.DeviceId == deviceId && x.Rating.VideoId == videoId);
                if (idx >= 0 && string.CompareOrdinal(r.RatedAtUtc ?? "", _ratings[idx].Rating.RatedAtUtc ?? "") >= 0)
                    _ratings[idx] = (shopKey, shopName, shopId, r);
                continue;
            }
            _ratings.Add((shopKey, shopName, shopId, r));
            added++;
        }
        foreach (var c in doc.Comments ?? new List<ShopComment>())
        {
            var commentId = (c.CommentId ?? "").Trim();
            var deviceId = (c.DeviceId ?? "").Trim();
            var text = (c.Text ?? "").Trim();
            if (commentId.Length == 0 || deviceId.Length == 0 || text.Length == 0) continue;
            var key = shopKey + "\u001f" + deviceId + "\u001f" + commentId;
            if (!_commentKeys.Add(key)) continue;
            _comments.Add((shopKey, shopName, shopId, c));
            added++;
        }
        ShopFilesImported++;
        return added;
    }

    public List<ProducerMovie> Compile()
    {
        var movies = new Dictionary<string, ProducerMovie>(StringComparer.Ordinal);
        ProducerMovie Movie(string videoId, string title, string fileName)
        {
            if (!movies.TryGetValue(videoId, out var m))
            {
                m = new ProducerMovie { VideoId = videoId, Title = title, FileName = fileName };
                movies[videoId] = m;
            }
            if (string.IsNullOrWhiteSpace(m.Title) && !string.IsNullOrWhiteSpace(title)) m.Title = title;
            if (string.IsNullOrWhiteSpace(m.FileName) && !string.IsNullOrWhiteSpace(fileName)) m.FileName = fileName;
            return m;
        }

        foreach (var row in _ratings)
        {
            var m = Movie(row.Rating.VideoId, row.Rating.Title, row.Rating.FileName);
            m.Ratings.Add(new ProducerRating
            {
                ShopName = row.ShopName,
                ShopId = row.ShopId,
                DeviceId = row.Rating.DeviceId,
                Rating = Math.Clamp(row.Rating.Rating, 1, 5),
                RatedAtUtc = row.Rating.RatedAtUtc,
            });
        }
        foreach (var row in _comments)
        {
            var m = Movie(row.Comment.VideoId, row.Comment.Title, row.Comment.FileName);
            m.Comments.Add(new ProducerComment
            {
                ShopName = row.ShopName,
                ShopId = row.ShopId,
                DeviceId = row.Comment.DeviceId,
                CommentId = row.Comment.CommentId,
                Text = row.Comment.Text,
                CreatedAtUtc = row.Comment.CreatedAtUtc,
            });
        }
        foreach (var m in movies.Values)
        {
            m.RatingCount = m.Ratings.Count;
            m.CommentCount = m.Comments.Count;
            m.AverageRating = m.RatingCount == 0 ? 0 : Math.Round(m.Ratings.Average(r => r.Rating), 2);
        }
        return movies.Values.OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.VideoId).ToList();
    }

    public ProducerFile BuildProducerFile(string? videoId = null)
    {
        var movies = Compile();
        if (!string.IsNullOrWhiteSpace(videoId))
            movies = movies.Where(m => m.VideoId == videoId).ToList();
        return new ProducerFile
        {
            ExportedAtUtc = DateTime.UtcNow.ToString("o"),
            Movies = movies,
        };
    }

    public string WriteProducerFile(string folder, string? videoId = null)
    {
        Directory.CreateDirectory(folder);
        var file = BuildProducerFile(videoId);
        var slug = string.IsNullOrWhiteSpace(videoId) ? "all" : Sanitize(videoId);
        var path = Path.Combine(folder, $"producer-feedback-{slug}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(file, JsonOpts));
        return path;
    }

    public void SaveState(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var dump = new
        {
            ratings = _ratings.Select(r => new { r.ShopKey, r.ShopName, r.ShopId, r.Rating }),
            comments = _comments.Select(c => new { c.ShopKey, c.ShopName, c.ShopId, c.Comment }),
            shopFilesImported = ShopFilesImported,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(dump, JsonOpts));
    }

    static string Sanitize(string name)
    {
        var chars = name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var s = new string(chars).Trim('-');
        return string.IsNullOrWhiteSpace(s) ? "movie" : s;
    }
}
