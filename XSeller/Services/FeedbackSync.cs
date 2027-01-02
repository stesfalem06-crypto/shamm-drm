using System.Text;

namespace XSeller.Services;

/// <summary>Reads the phone feedback file over MTP (or a local JSON dump) and merges it. Missing file is not an error.</summary>
public static class FeedbackSync
{
    public sealed record Result(bool Found, FeedbackStore.SyncCounts? Counts, string Message);

    public static Result FromJson(string? json, FeedbackStore store, string? fallbackDeviceId = null, string? fallbackModel = null)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new Result(false, null, "No ratings file on this phone.");
        var doc = FeedbackFormat.ParsePhone(json);
        if (doc == null)
            return new Result(true, null, "Ratings file on this phone could not be read.");
        var counts = store.MergePhone(doc, fallbackDeviceId, fallbackModel);
        try { BackupService.Schedule(); } catch { }
        return new Result(true, counts, counts.Summary);
    }

    public static Result FromMtp(MtpService mtp, string mtpId, FeedbackStore store, string? fallbackDeviceId, string? fallbackModel)
    {
        try
        {
            var json = mtp.ReadFeedbackJson(mtpId);
            return FromJson(json, store, fallbackDeviceId, fallbackModel);
        }
        catch (Exception ex)
        {
            AdbService.Log("feedback sync: " + ex.Message);
            return new Result(false, null, "Could not read ratings from this phone.");
        }
    }
}
