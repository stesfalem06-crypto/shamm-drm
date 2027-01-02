using Microsoft.Data.Sqlite;

namespace XSeller.Services;

/// <summary>
/// One billable encrypted transfer per (VideoId, phone fingerprint).
/// The fingerprint is the same device-binding identity used for .shammkey.
/// </summary>
public sealed class TransferDedupe
{
    private readonly string _connString;
    private readonly object _gate = new();

    public TransferDedupe(string dbPath)
    {
        _connString = "Data Source=" + dbPath;
        Ensure(dbPath);
    }

    public static string NormVideo(string videoId) => (videoId ?? "").Trim();

    public static string NormFingerprint(string fingerprintHex) =>
        (fingerprintHex ?? "").Trim().ToLowerInvariant();

    public bool AlreadyCounted(string videoId, string fingerprintHex)
    {
        var vid = NormVideo(videoId);
        var fp = NormFingerprint(fingerprintHex);
        if (vid.Length == 0 || fp.Length == 0) return false;
        lock (_gate)
        {
            using var conn = Open();
            return Exists(conn, vid, fp);
        }
    }

    /// <summary>Claim this movie for this phone. False when it was already counted.</summary>
    public bool TryClaim(string videoId, string fingerprintHex)
    {
        var vid = NormVideo(videoId);
        var fp = NormFingerprint(fingerprintHex);
        if (vid.Length == 0 || fp.Length < 16) return false;
        lock (_gate)
        {
            using var conn = Open();
            return Insert(conn, vid, fp);
        }
    }

    /// <summary>Claim inside an existing ledger transaction. Caller holds LedgerGate.</summary>
    public static bool TryClaim(SqliteConnection conn, SqliteTransaction tx, string videoId, string fingerprintHex)
    {
        var vid = NormVideo(videoId);
        var fp = NormFingerprint(fingerprintHex);
        if (vid.Length == 0 || fp.Length < 16) return false;
        Ensure(conn);
        if (Exists(conn, vid, fp, tx)) return false;
        return Insert(conn, vid, fp, tx);
    }

    public static void Ensure(string dbPath)
    {
        using var conn = new SqliteConnection("Data Source=" + dbPath);
        conn.Open();
        Ensure(conn);
    }

    public static void Ensure(SqliteConnection conn)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS counted_packages (
                VideoId TEXT NOT NULL,
                FingerprintHex TEXT NOT NULL,
                CountedAtUtc TEXT NOT NULL,
                PRIMARY KEY (VideoId, FingerprintHex)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>SHK2 keys list recipient fingerprints. A legacy 60-byte key has no id.</summary>
    public static bool KeyCoversPhone(byte[]? key, byte[] fingerprint)
    {
        if (key == null || fingerprint.Length != 32) return false;
        if (key.Length == 60) return true;
        if (key.Length < 8 || key[0] != (byte)'S' || key[1] != (byte)'H' || key[2] != (byte)'K' || key[3] != (byte)'2')
            return false;
        var count = key[5];
        var offset = 8;
        for (var i = 0; i < count; i++)
        {
            if (offset + 32 > key.Length) return false;
            if (key.AsSpan(offset, 32).SequenceEqual(fingerprint)) return true;
            offset += 32 + 60;
        }
        return false;
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connString);
        conn.Open();
        return conn;
    }

    private static bool Exists(SqliteConnection conn, string videoId, string fingerprintHex, SqliteTransaction? tx = null)
    {
        var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT 1 FROM counted_packages WHERE VideoId=$v AND FingerprintHex=$f LIMIT 1;";
        cmd.Parameters.AddWithValue("$v", videoId);
        cmd.Parameters.AddWithValue("$f", fingerprintHex);
        return cmd.ExecuteScalar() != null;
    }

    private static bool Insert(SqliteConnection conn, string videoId, string fingerprintHex, SqliteTransaction? tx = null)
    {
        var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT OR IGNORE INTO counted_packages (VideoId, FingerprintHex, CountedAtUtc)
            VALUES ($v, $f, $t);
            """;
        cmd.Parameters.AddWithValue("$v", videoId);
        cmd.Parameters.AddWithValue("$f", fingerprintHex);
        cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("O"));
        return cmd.ExecuteNonQuery() == 1;
    }
}
