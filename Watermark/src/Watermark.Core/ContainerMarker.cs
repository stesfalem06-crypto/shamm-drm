namespace Watermark.Core;

public static class ContainerMarker
{
    public static string Detect(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> header = stackalloc byte[16];
        var read = fs.Read(header);
        if (read < 12)
            return "unknown";
        if (EbmlMarker.LooksLike(header))
            return "mkv";
        if (AviMarker.LooksLike(header))
            return "avi";
        if (IsoBmffMarker.LooksLike(header))
            return "mp4";
        return "unknown";
    }

    public static void WriteEnvelope(string path, byte[] envelope)
    {
        var kind = Detect(path);
        switch (kind)
        {
            case "mp4":
                IsoBmffMarker.Write(path, envelope);
                break;
            case "mkv":
                EbmlMarker.Write(path, envelope);
                break;
            case "avi":
                AviMarker.Write(path, envelope);
                break;
            default:
                throw new NotSupportedException("This file is not a supported MP4, MKV/WebM, or AVI video.");
        }
    }

    public static ReadResult Read(string path, byte[] key)
    {
        if (!File.Exists(path))
            return ReadResult.Unsupported(path, "File not found.");

        string kind;
        try
        {
            kind = Detect(path);
        }
        catch (Exception ex)
        {
            return ReadResult.Unsupported(path, "Could not open the file. " + ex.Message);
        }

        if (kind == "unknown")
            return ReadResult.Unsupported(path, "Unsupported container. Use MP4, MOV, MKV, WebM, or AVI.");

        byte[]? envelope = null;
        bool slotPresent = false;
        string error = "";
        bool parsed;
        try
        {
            parsed = kind switch
            {
                "mp4" => IsoBmffMarker.TryRead(path, out envelope, out slotPresent, out error),
                "mkv" => EbmlMarker.TryRead(path, out envelope, out slotPresent, out error),
                "avi" => AviMarker.TryRead(path, out envelope, out slotPresent, out error),
                _ => false
            };
            if (kind is not ("mp4" or "mkv" or "avi"))
            {
                envelope = null;
                slotPresent = false;
                error = "Unsupported container.";
            }
        }
        catch (Exception ex)
        {
            return ReadResult.Damaged(path, ex.Message);
        }

        if (!parsed)
        {
            if (slotPresent)
                return ReadResult.Damaged(path, error);
            return ReadResult.Unsupported(path, string.IsNullOrWhiteSpace(error) ? "Could not read the container." : error);
        }

        if (!slotPresent || envelope is null)
            return ReadResult.NoCode(path);

        if (!MarkCrypto.TryOpen(key, envelope, out var payload, out var openError) || payload is null)
            return ReadResult.Damaged(path, openError);

        return ReadResult.Found(path, payload);
    }
}
