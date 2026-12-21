using System.IO;
using Microsoft.Data.Sqlite;

namespace XSeller.Services;

/// <summary>
/// Shop copy of phone ratings and comments. Lives in the same ledger.db as sales,
/// so the existing hidden encrypted backups cover it.
/// </summary>
public sealed class FeedbackStore
{
    readonly string _connString;

    public FeedbackStore(string dbPath)
    {
        _connString = $"Data Source={dbPath}";
        EnsureSchema();
    }

    public void EnsureSchema()
    {
        using var conn = Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS feedback_ratings (
                DeviceId TEXT NOT NULL,
                VideoId TEXT NOT NULL,
                DeviceModel TEXT NOT NULL DEFAULT '',
                FileName TEXT NOT NULL DEFAULT '',
                Title TEXT NOT NULL DEFAULT '',
                Rating INTEGER NOT NULL DEFAULT 0,
                RatedAtUtc TEXT NOT NULL DEFAULT '',
                Liked INTEGER NOT NULL DEFAULT 0,
                Favorite INTEGER NOT NULL DEFAULT 0,
                SyncedAtUtc TEXT NOT NULL DEFAULT '',
                PRIMARY KEY (DeviceId, VideoId)
            );
            CREATE TABLE IF NOT EXISTS feedback_comments (
                DeviceId TEXT NOT NULL,
                CommentId TEXT NOT NULL,
                DeviceModel TEXT NOT NULL DEFAULT '',
                VideoId TEXT NOT NULL DEFAULT '',
                FileName TEXT NOT NULL DEFAULT '',
                Title TEXT NOT NULL DEFAULT '',
                Text TEXT NOT NULL DEFAULT '',
                CreatedAtUtc TEXT NOT NULL DEFAULT '',
                SyncedAtUtc TEXT NOT NULL DEFAULT '',
                PRIMARY KEY (DeviceId, CommentId)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public sealed record SyncCounts(int RatingsUpserted, int CommentsInserted, int CommentsSkipped, int ItemsSeen)
    {
        public string Summary =>
            RatingsUpserted == 0 && CommentsInserted == 0
                ? (ItemsSeen == 0 ? "No ratings or comments on this phone." : "Ratings and comments already up to date.")
                : $"Synced {RatingsUpserted} rating(s) and {CommentsInserted} new comment(s).";
    }

    /// <summary>Merge one phone file. Same device+video updates the rating; same device+comment id is ignored.</summary>
    public SyncCounts MergePhone(FeedbackFormat.PhoneFile file, string? fallbackDeviceId = null, string? fallbackModel = null)
    {
        var deviceId = string.IsNullOrWhiteSpace(file.DeviceId) ? (fallbackDeviceId ?? "") : file.DeviceId.Trim();
        if (string.IsNullOrWhiteSpace(deviceId))
            return new SyncCounts(0, 0, 0, file.Items.Count);
        var model = string.IsNullOrWhiteSpace(file.Model) ? (fallbackModel ?? "") : file.Model;
        var now = DateTime.UtcNow.ToString("o");
        var ratings = 0;
        var inserted = 0;
        var skipped = 0;
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        foreach (var item in file.Items)
        {
            if (item.Rating > 0)
            {
                var up = conn.CreateCommand();
                up.Transaction = tx;
                up.CommandText = """
                    INSERT INTO feedback_ratings
                        (DeviceId, VideoId, DeviceModel, FileName, Title, Rating, RatedAtUtc, Liked, Favorite, SyncedAtUtc)
                    VALUES ($d, $v, $m, $f, $t, $r, $ra, $l, $fav, $s)
                    ON CONFLICT(DeviceId, VideoId) DO UPDATE SET
                        DeviceModel=excluded.DeviceModel,
                        FileName=excluded.FileName,
                        Title=excluded.Title,
                        Rating=excluded.Rating,
                        RatedAtUtc=excluded.RatedAtUtc,
                        Liked=excluded.Liked,
                        Favorite=excluded.Favorite,
                        SyncedAtUtc=excluded.SyncedAtUtc
                    WHERE excluded.RatedAtUtc >= feedback_ratings.RatedAtUtc
                       OR feedback_ratings.RatedAtUtc = '';
                    """;
                up.Parameters.AddWithValue("$d", deviceId);
                up.Parameters.AddWithValue("$v", item.VideoId);
                up.Parameters.AddWithValue("$m", model);
                up.Parameters.AddWithValue("$f", item.FileName);
                up.Parameters.AddWithValue("$t", item.Title);
                up.Parameters.AddWithValue("$r", item.Rating);
                up.Parameters.AddWithValue("$ra", item.RatedAtUtc ?? "");
                up.Parameters.AddWithValue("$l", item.Liked ? 1 : 0);
                up.Parameters.AddWithValue("$fav", item.Favorite ? 1 : 0);
                up.Parameters.AddWithValue("$s", now);
                ratings += up.ExecuteNonQuery() > 0 ? 1 : 0;
            }
            else
            {
                // Still remember like/favorite even without a star rating.
                if (item.Liked || item.Favorite)
                {
                    var up = conn.CreateCommand();
                    up.Transaction = tx;
                    up.CommandText = """
                        INSERT INTO feedback_ratings
                            (DeviceId, VideoId, DeviceModel, FileName, Title, Rating, RatedAtUtc, Liked, Favorite, SyncedAtUtc)
                        VALUES ($d, $v, $m, $f, $t, 0, '', $l, $fav, $s)
                        ON CONFLICT(DeviceId, VideoId) DO UPDATE SET
                            DeviceModel=excluded.DeviceModel,
                            FileName=excluded.FileName,
                            Title=excluded.Title,
                            Liked=excluded.Liked,
                            Favorite=excluded.Favorite,
                            SyncedAtUtc=excluded.SyncedAtUtc;
                        """;
                    up.Parameters.AddWithValue("$d", deviceId);
                    up.Parameters.AddWithValue("$v", item.VideoId);
                    up.Parameters.AddWithValue("$m", model);
                    up.Parameters.AddWithValue("$f", item.FileName);
                    up.Parameters.AddWithValue("$t", item.Title);
                    up.Parameters.AddWithValue("$l", item.Liked ? 1 : 0);
                    up.Parameters.AddWithValue("$fav", item.Favorite ? 1 : 0);
                    up.Parameters.AddWithValue("$s", now);
                    up.ExecuteNonQuery();
                }
            }

            foreach (var c in item.Comments)
            {
                var ins = conn.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT OR IGNORE INTO feedback_comments
                        (DeviceId, CommentId, DeviceModel, VideoId, FileName, Title, Text, CreatedAtUtc, SyncedAtUtc)
                    VALUES ($d, $c, $m, $v, $f, $t, $x, $ca, $s);
                    """;
                ins.Parameters.AddWithValue("$d", deviceId);
                ins.Parameters.AddWithValue("$c", c.Id);
                ins.Parameters.AddWithValue("$m", model);
                ins.Parameters.AddWithValue("$v", item.VideoId);
                ins.Parameters.AddWithValue("$f", item.FileName);
                ins.Parameters.AddWithValue("$t", item.Title);
                ins.Parameters.AddWithValue("$x", c.Text);
                ins.Parameters.AddWithValue("$ca", c.CreatedAtUtc ?? "");
                ins.Parameters.AddWithValue("$s", now);
                if (ins.ExecuteNonQuery() > 0) inserted++;
                else skipped++;
            }
        }
        tx.Commit();
        return new SyncCounts(ratings, inserted, skipped, file.Items.Count);
    }

    public List<FeedbackFormat.ShopRating> AllRatings()
    {
        using var conn = Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DeviceId, DeviceModel, VideoId, FileName, Title, Rating, RatedAtUtc, Liked, Favorite, SyncedAtUtc FROM feedback_ratings;";
        var list = new List<FeedbackFormat.ShopRating>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new FeedbackFormat.ShopRating
            {
                DeviceId = r.GetString(0),
                DeviceModel = r.GetString(1),
                VideoId = r.GetString(2),
                FileName = r.GetString(3),
                Title = r.GetString(4),
                Rating = r.GetInt32(5),
                RatedAtUtc = r.GetString(6),
                Liked = r.GetInt32(7) != 0,
                Favorite = r.GetInt32(8) != 0,
                SyncedAtUtc = r.GetString(9),
            });
        }
        return list;
    }

    public List<FeedbackFormat.ShopComment> AllComments()
    {
        using var conn = Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DeviceId, DeviceModel, VideoId, FileName, Title, CommentId, Text, CreatedAtUtc, SyncedAtUtc FROM feedback_comments;";
        var list = new List<FeedbackFormat.ShopComment>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new FeedbackFormat.ShopComment
            {
                DeviceId = r.GetString(0),
                DeviceModel = r.GetString(1),
                VideoId = r.GetString(2),
                FileName = r.GetString(3),
                Title = r.GetString(4),
                CommentId = r.GetString(5),
                Text = r.GetString(6),
                CreatedAtUtc = r.GetString(7),
                SyncedAtUtc = r.GetString(8),
            });
        }
        return list;
    }

    public FeedbackFormat.ShopExport BuildExport(string shopName, string shopId) => new()
    {
        ShopName = shopName,
        ShopId = shopId,
        ExportedAtUtc = DateTime.UtcNow.ToString("o"),
        Ratings = AllRatings(),
        Comments = AllComments(),
    };

    public string WriteExport(string folder, string shopName, string shopId)
    {
        Directory.CreateDirectory(folder);
        var name = $"xseller-feedback-{Sanitize(shopName)}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json";
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, FeedbackFormat.ToJson(BuildExport(shopName, shopId)));
        return path;
    }

    SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connString);
        conn.Open();
        return conn;
    }

    static string Sanitize(string name)
    {
        var chars = name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var s = new string(chars).Trim('-');
        return string.IsNullOrWhiteSpace(s) ? "shop" : s;
    }
}
