using XSeller.Services;
using Xunit;

namespace XSeller.Tests;

public class TransferDedupeTests : IDisposable
{
    private readonly string _dir;
    private readonly string _db;
    private readonly TransferDedupe _dedupe;
    private const string PhoneA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string PhoneB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    public TransferDedupeTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "xseller-dedupe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _db = Path.Combine(_dir, "ledger.db");
        _dedupe = new TransferDedupe(_db);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void Repeat_to_same_phone_counts_once()
    {
        Assert.True(_dedupe.TryClaim("movie-1", PhoneA));
        Assert.False(_dedupe.TryClaim("movie-1", PhoneA));
        Assert.True(_dedupe.AlreadyCounted("movie-1", PhoneA.ToUpperInvariant()));
    }

    [Fact]
    public void Parallel_duplicate_counts_once()
    {
        var wins = 0;
        Parallel.For(0, 16, _ =>
        {
            if (_dedupe.TryClaim("movie-2", PhoneA)) Interlocked.Increment(ref wins);
        });
        Assert.Equal(1, wins);
        Assert.True(_dedupe.AlreadyCounted("movie-2", PhoneA));
    }

    [Fact]
    public void Different_phone_or_movie_counts()
    {
        Assert.True(_dedupe.TryClaim("movie-1", PhoneA));
        Assert.True(_dedupe.TryClaim("movie-1", PhoneB));
        Assert.True(_dedupe.TryClaim("movie-9", PhoneA));
        Assert.False(_dedupe.AlreadyCounted("movie-1", "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc"));
    }

    [Fact]
    public void Pass_and_family_paths_use_the_same_fingerprint_key()
    {
        // Weekly pass and family sends record the same protected movie against the
        // phone fingerprint. A second send on either path must not claim again.
        Assert.True(_dedupe.TryClaim("pass-movie", PhoneA));
        Assert.False(_dedupe.TryClaim("pass-movie", PhoneA));
        Assert.True(_dedupe.TryClaim("family-movie", PhoneA));
        Assert.False(_dedupe.TryClaim("family-movie", PhoneA));
        Assert.True(_dedupe.TryClaim("family-movie", PhoneB));
    }

    [Fact]
    public void Arrival_reconcile_does_not_double_count()
    {
        Assert.True(_dedupe.TryClaim("arrived", PhoneA));
        // Reconnect reconcile sees the same pending movie again.
        Assert.False(_dedupe.TryClaim("arrived", PhoneA));
        Assert.True(_dedupe.AlreadyCounted("arrived", PhoneA));
    }

    [Fact]
    public void Key_for_this_phone_is_detected_from_the_recipient_list()
    {
        var phone = Convert.FromHexString(PhoneA);
        var other = Convert.FromHexString(PhoneB);
        var key = new byte[8 + 32 + 60];
        key[0] = (byte)'S'; key[1] = (byte)'H'; key[2] = (byte)'K'; key[3] = (byte)'2';
        key[4] = 2; key[5] = 1;
        phone.CopyTo(key, 8);
        Assert.True(TransferDedupe.KeyCoversPhone(key, phone));
        Assert.False(TransferDedupe.KeyCoversPhone(key, other));
    }
}
