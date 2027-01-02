using System.IO;
using Microsoft.Data.Sqlite;
using XSeller.Models;

namespace XSeller.Services;

/// <summary>
/// Local transfer ledger. Lives at %DOCUMENTS%\XSeller\ledger.db.
///
/// SECURITY NOTE: this is a plain SQLite file today, readable by anyone
/// with access to the shop PC. Given the trust model (USB-visit settlement,
/// shop owner has no reason to want to inflate their own debt downward
/// undetected - the agent's copy of history plus repeated visits catches
/// tampering) this is an acceptable starting point, but it is NOT
/// tamper-proof. Phase 5 adds a signed/HMAC-chained ledger (each row's hash
/// includes the previous row's hash) so any edited-in-place row breaks the
/// chain and X Seller can detect and flag it on next launch. Flagging this
/// now rather than silently shipping a weaker guarantee than "secure
/// database" implies.
/// </summary>
public class LedgerDatabase
{
    private readonly string _dbPath;
    private readonly string _connString;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "XSeller", "ledger.db");

    public LedgerDatabase() : this(DefaultPath) { }

    public LedgerDatabase(string dbPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        _dbPath = dbPath;
        _connString = $"Data Source={_dbPath}";
        EnsureSchema();
    }

    private void EnsureSchema()
    {
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS ledger (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                VideoId TEXT NOT NULL,
                VideoTitle TEXT NOT NULL,
                DeviceSerial TEXT NOT NULL,
                DeviceModel TEXT NOT NULL,
                TokenPrice INTEGER NOT NULL,
                SentAtUtc TEXT NOT NULL,
                Settled INTEGER NOT NULL DEFAULT 0
            );
            """;
        cmd.ExecuteNonQuery();

        // Migration (accounts / attribution). Additive only: old rows keep working.
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var info = conn.CreateCommand();
        info.CommandText = "PRAGMA table_info(ledger);";
        using (var r = info.ExecuteReader()) while (r.Read()) existing.Add(r.GetString(1));
        void Add(string col, string ddl)
        {
            if (existing.Contains(col)) return;
            var c = conn.CreateCommand();
            c.CommandText = $"ALTER TABLE ledger ADD COLUMN {col} {ddl};";
            c.ExecuteNonQuery();
        }
        Add("UserId", "TEXT NOT NULL DEFAULT 'default'");
        Add("UserName", "TEXT NOT NULL DEFAULT 'Default'");
        Add("ShopId", "TEXT NOT NULL DEFAULT ''");
        Add("Kind", "TEXT NOT NULL DEFAULT 'protected'");
        Add("Category", "TEXT NOT NULL DEFAULT 'protected'");
        Add("PrevHash", "TEXT");
        Add("RowHash", "TEXT");
        Add("FingerprintHex", "TEXT NOT NULL DEFAULT ''");
        Add("DistributorCode", "TEXT NOT NULL DEFAULT ''");
        Add("PriceTier", "INTEGER NOT NULL DEFAULT 0");
        TransferDedupe.Ensure(conn);
        var idx = conn.CreateCommand();
        idx.CommandText = """
            CREATE INDEX IF NOT EXISTS ix_ledger_sent ON ledger(SentAtUtc);
            -- Append-only: sale rows can't be deleted or have their sale fields edited
            -- (only Settled / hash backfill may change). Removing these triggers or editing the
            -- file directly is still detectable via the hash chain (see LedgerChain).
            CREATE TRIGGER IF NOT EXISTS ledger_no_delete BEFORE DELETE ON ledger
              BEGIN SELECT RAISE(ABORT, 'ledger is append-only'); END;
            DROP TRIGGER IF EXISTS ledger_no_edit;
            CREATE TRIGGER ledger_no_edit BEFORE UPDATE OF
              VideoId, VideoTitle, DeviceSerial, DeviceModel, TokenPrice, SentAtUtc, UserId, UserName, ShopId, Kind, Category, FingerprintHex, DistributorCode, PriceTier
              ON ledger BEGIN SELECT RAISE(ABORT, 'ledger is append-only'); END;
            """;
        idx.ExecuteNonQuery();
        LedgerChain.Backfill(conn);
        // Ratings/comments collected from phones. Same DB file, so hidden backups cover them.
        var fb = conn.CreateCommand();
        fb.CommandText = """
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
        fb.ExecuteNonQuery();
    }

    public string ConnectionString => _connString;

    public DateTime LastSaleTimeUtc()
    {
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT SentAtUtc FROM ledger ORDER BY Id DESC LIMIT 1;";
        return cmd.ExecuteScalar() is string s && DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
            ? t.ToUniversalTime() : DateTime.MinValue;
    }

    public string? GetSaleHash(long id)
    {
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT RowHash FROM ledger WHERE Id=$i;";
        cmd.Parameters.AddWithValue("$i", id);
        return cmd.ExecuteScalar() as string;
    }
    public string DbPath => _dbPath;

    public void RecordTransfer(LedgerEntry entry)
    {
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        using var tx = conn.BeginTransaction();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ledger (VideoId, VideoTitle, DeviceSerial, DeviceModel, TokenPrice, SentAtUtc, Settled,
                                UserId, UserName, ShopId, Kind, Category, FingerprintHex, DistributorCode, PriceTier)
            VALUES ($vid, $title, $serial, $model, $price, $sent, 0, $uid, $uname, $shop, $kind, $cat, $fp, $dist, $tier);
            """;
        cmd.Parameters.AddWithValue("$uid", entry.UserId);
        cmd.Parameters.AddWithValue("$uname", entry.UserName);
        cmd.Parameters.AddWithValue("$shop", entry.ShopId);
        cmd.Parameters.AddWithValue("$kind", entry.Kind);
        cmd.Parameters.AddWithValue("$cat", entry.Category);
        cmd.Parameters.AddWithValue("$vid", entry.VideoId);
        cmd.Parameters.AddWithValue("$title", entry.VideoTitle);
        cmd.Parameters.AddWithValue("$serial", entry.DeviceSerial);
        cmd.Parameters.AddWithValue("$model", entry.DeviceModel);
        cmd.Parameters.AddWithValue("$price", entry.TokenPrice);
        cmd.Parameters.AddWithValue("$sent", entry.SentAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$fp", entry.FingerprintHex ?? "");
        cmd.Parameters.AddWithValue("$dist", entry.DistributorCode ?? "");
        cmd.Parameters.AddWithValue("$tier", entry.PriceTier);
        cmd.ExecuteNonQuery();
        LedgerChain.SealLast(conn);
        tx.Commit();
        BackupService.Schedule();
        LedgerChain.NoteTime(entry.SentAtUtc);
        try
        {
            var h = conn.CreateCommand();
            h.CommandText = "SELECT Id, RowHash FROM ledger ORDER BY Id DESC LIMIT 1;";
            using var r = h.ExecuteReader();
            if (r.Read()) Accounts.Instance.Set("ledger_head", $"{r.GetInt64(0)}|{r.GetString(1)}");
        }
        catch { }
    }

    public bool AlreadyCounted(string videoId, string fingerprintHex)
    {
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        TransferDedupe.Ensure(conn);
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM counted_packages WHERE VideoId=$v AND FingerprintHex=$f LIMIT 1;";
        cmd.Parameters.AddWithValue("$v", TransferDedupe.NormVideo(videoId));
        cmd.Parameters.AddWithValue("$f", TransferDedupe.NormFingerprint(fingerprintHex));
        return cmd.ExecuteScalar() != null;
    }

    /// <summary>
    /// Insert one protected ledger row only if this phone fingerprint has not
    /// already been counted for this VideoId. Returns false when it is a repeat.
    /// </summary>
    public bool TryRecordProtected(LedgerEntry entry)
    {
        var fp = TransferDedupe.NormFingerprint(entry.FingerprintHex);
        entry.FingerprintHex = fp;
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        using var tx = conn.BeginTransaction();
        if (!TransferDedupe.TryClaim(conn, tx, entry.VideoId, fp))
        {
            tx.Rollback();
            return false;
        }
        var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO ledger (VideoId, VideoTitle, DeviceSerial, DeviceModel, TokenPrice, SentAtUtc, Settled,
                                UserId, UserName, ShopId, Kind, Category, FingerprintHex, DistributorCode, PriceTier)
            VALUES ($vid, $title, $serial, $model, $price, $sent, 0, $uid, $uname, $shop, $kind, $cat, $fp, $dist, $tier);
            """;
        cmd.Parameters.AddWithValue("$uid", entry.UserId);
        cmd.Parameters.AddWithValue("$uname", entry.UserName);
        cmd.Parameters.AddWithValue("$shop", entry.ShopId);
        cmd.Parameters.AddWithValue("$kind", entry.Kind);
        cmd.Parameters.AddWithValue("$cat", entry.Category);
        cmd.Parameters.AddWithValue("$vid", entry.VideoId);
        cmd.Parameters.AddWithValue("$title", entry.VideoTitle);
        cmd.Parameters.AddWithValue("$serial", entry.DeviceSerial);
        cmd.Parameters.AddWithValue("$model", entry.DeviceModel);
        cmd.Parameters.AddWithValue("$price", entry.TokenPrice);
        cmd.Parameters.AddWithValue("$sent", entry.SentAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$fp", fp);
        cmd.Parameters.AddWithValue("$dist", entry.DistributorCode ?? "");
        cmd.Parameters.AddWithValue("$tier", entry.PriceTier);
        cmd.ExecuteNonQuery();
        LedgerChain.SealLast(conn);
        tx.Commit();
        BackupService.Schedule();
        LedgerChain.NoteTime(entry.SentAtUtc);
        try
        {
            var h = conn.CreateCommand();
            h.CommandText = "SELECT Id, RowHash FROM ledger ORDER BY Id DESC LIMIT 1;";
            using var r = h.ExecuteReader();
            if (r.Read()) Accounts.Instance.Set("ledger_head", $"{r.GetInt64(0)}|{r.GetString(1)}");
        }
        catch { }
        return true;
    }

    public int GetOutstandingDebt()
    {
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(SUM(TokenPrice), 0) FROM ledger WHERE Settled = 0 AND Kind = 'protected';";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Flips the given row IDs to Settled = 1. Returns how many
    /// rows were actually updated (lets the UI confirm nothing was
    /// skipped/missing).</summary>
    public int MarkSettled(List<int> ids)
    {
        if (ids.Count == 0) return 0;
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        using var tx = conn.BeginTransaction();
        var updated = 0;
        foreach (var id in ids)
        {
            var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE ledger SET Settled = 1 WHERE Id = $id AND Settled = 0;";
            cmd.Parameters.AddWithValue("$id", id);
            updated += cmd.ExecuteNonQuery();
        }
        tx.Commit();
        return updated;
    }

    public List<LedgerEntry> GetRecentTransfers(int limit = 50)
    {
        var results = new List<LedgerEntry>();
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, VideoId, VideoTitle, DeviceSerial, DeviceModel, TokenPrice, SentAtUtc, Settled, " +
                           "UserId, UserName, ShopId, Kind, Category FROM ledger ORDER BY Id DESC LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new LedgerEntry
            {
                Id = reader.GetInt32(0),
                VideoId = reader.GetString(1),
                VideoTitle = reader.GetString(2),
                DeviceSerial = reader.GetString(3),
                DeviceModel = reader.GetString(4),
                TokenPrice = reader.GetInt32(5),
                SentAtUtc = DateTime.Parse(reader.GetString(6)),
                Settled = reader.GetInt32(7) == 1,
                UserId = reader.GetString(8),
                UserName = reader.GetString(9),
                ShopId = reader.GetString(10),
                Kind = reader.GetString(11),
                Category = reader.GetString(12),
            });
        }
        return results;
    }

    public sealed record ProtectedTransferStats(int AllTime, int Today, List<(string Title, string VideoId, int Count)> PerFile);

    public DistributorBilling.Report GetDistributorReport()
    {
        var sales = new List<DistributorBilling.Sale>();
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT VideoId, VideoTitle, DistributorCode, TokenPrice, SentAtUtc, Kind FROM ledger;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var sent = DateTime.Parse(reader.GetString(4), null, System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime();
            sales.Add(new DistributorBilling.Sale(
                reader.GetString(0), reader.GetString(1),
                reader.IsDBNull(2) ? "" : reader.GetString(2),
                reader.GetInt32(3), sent,
                reader.IsDBNull(5) ? "protected" : reader.GetString(5)));
        }
        return DistributorBilling.Summarize(sales, DateTime.Today);
    }

    /// <summary>Successful encrypted (.shammvid) transfers already stored in the ledger.</summary>
    public ProtectedTransferStats GetProtectedTransferStats()
    {
        var all = 0;
        var today = 0;
        var map = new Dictionary<string, (string Title, int Count)>(StringComparer.OrdinalIgnoreCase);
        var startLocal = DateTime.Today;
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT VideoId, VideoTitle, SentAtUtc, Kind FROM ledger;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var kind = reader.IsDBNull(3) ? "protected" : reader.GetString(3);
            if (!string.Equals(kind, "protected", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(kind, "pass-use", StringComparison.OrdinalIgnoreCase)) continue;
            all++;
            var sent = DateTime.Parse(reader.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime();
            if (sent >= startLocal) today++;
            var id = reader.GetString(0);
            var title = reader.GetString(1);
            if (map.TryGetValue(id, out var cur)) map[id] = (cur.Title, cur.Count + 1);
            else map[id] = (title, 1);
        }
        var per = map.Select(kv => (kv.Value.Title, kv.Key, kv.Value.Count))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Title).Take(40).ToList();
        return new ProtectedTransferStats(all, today, per);
    }

    /// <summary>All sales (protected + plain) in [fromUtc, toUtc) for the admin dashboard.</summary>
    public List<LedgerEntry> GetSales(DateTime fromUtc, DateTime toUtc)
    {
        var results = new List<LedgerEntry>();
        using var conn = new SqliteConnection(_connString);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, VideoId, VideoTitle, DeviceSerial, DeviceModel, TokenPrice, SentAtUtc, Settled, " +
                          "UserId, UserName, ShopId, Kind, Category FROM ledger ORDER BY Id;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var sent = DateTime.Parse(reader.GetString(6), null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
            if (sent < fromUtc || sent >= toUtc) continue;
            results.Add(new LedgerEntry
            {
                Id = reader.GetInt32(0), VideoId = reader.GetString(1), VideoTitle = reader.GetString(2),
                DeviceSerial = reader.GetString(3), DeviceModel = reader.GetString(4), TokenPrice = reader.GetInt32(5),
                SentAtUtc = sent, Settled = reader.GetInt32(7) == 1, UserId = reader.GetString(8),
                UserName = reader.GetString(9), ShopId = reader.GetString(10), Kind = reader.GetString(11),
                Category = reader.GetString(12),
            });
        }
        return results;
    }
}
