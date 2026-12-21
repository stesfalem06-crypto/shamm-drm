namespace Watermark.Core;

/// <summary>
/// Writes the mark as a RIFF JUNK chunk. Players skip JUNK, so AVI playback
/// stays unchanged. The RIFF size field is updated to include the new chunk.
/// </summary>
internal static class AviMarker
{
    public static bool LooksLike(ReadOnlySpan<byte> header) =>
        header.Length >= 12 &&
        BinaryIo.FourCcEquals(header, 0, "RIFF") &&
        (BinaryIo.FourCcEquals(header, 8, "AVI ") || BinaryIo.FourCcEquals(header, 8, "AVIX"));

    public static void Write(string path, byte[] envelope)
    {
        StripExistingMarks(path);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        AppendJunk(fs, envelope);
    }

    public static bool TryRead(string path, out byte[]? envelope, out bool slotPresent, out string error)
    {
        envelope = null;
        slotPresent = false;
        error = "";

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!TryWalk(fs, out var chunks, out error))
            return false;

        foreach (var chunk in chunks)
        {
            if (chunk.Id != "JUNK" || chunk.DataSize < MarkCrypto.HeaderSize)
                continue;

            var preview = new byte[MarkCrypto.HeaderSize];
            fs.Position = chunk.DataOffset;
            fs.ReadExactly(preview);
            if (!MarkCrypto.LooksLikeEnvelope(preview))
                continue;

            slotPresent = true;
            var payload = new byte[chunk.DataSize];
            fs.Position = chunk.DataOffset;
            fs.ReadExactly(payload);
            envelope = payload;
            return true;
        }

        return true;
    }

    private static void StripExistingMarks(string path)
    {
        List<Chunk> marks;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (!TryWalk(fs, out var chunks, out var error))
                throw new InvalidDataException(error);
            marks = chunks.Where(c => c.Id == "JUNK" && ChunkHasOurMark(fs, c)).OrderBy(c => c.Offset).ToList();
        }

        if (marks.Count == 0)
            return;

        var temp = path + ".shwm-tmp";
        try
        {
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long cursor = 0;
                var buffer = new byte[1024 * 1024];
                foreach (var mark in marks)
                {
                    CopyRange(input, output, cursor, mark.Offset - cursor, buffer);
                    cursor = mark.Offset + mark.TotalSize;
                }
                CopyRange(input, output, cursor, input.Length - cursor, buffer);
            }

            File.Copy(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }

        using var rewritten = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        UpdateLastRiffSize(rewritten);
    }

    private static bool ChunkHasOurMark(FileStream fs, Chunk chunk)
    {
        if (chunk.DataSize < MarkCrypto.HeaderSize)
            return false;
        var preview = new byte[4];
        fs.Position = chunk.DataOffset;
        fs.ReadExactly(preview);
        return preview.AsSpan().SequenceEqual(MarkCrypto.Magic);
    }

    private static void AppendJunk(FileStream fs, byte[] envelope)
    {
        var pad = envelope.Length % 2;
        var chunk = new byte[8 + envelope.Length + pad];
        chunk[0] = (byte)'J';
        chunk[1] = (byte)'U';
        chunk[2] = (byte)'N';
        chunk[3] = (byte)'K';
        BinaryIo.WriteU32Le(chunk, 4, (uint)envelope.Length);
        envelope.CopyTo(chunk, 8);

        fs.Position = fs.Length;
        fs.Write(chunk);
        UpdateLastRiffSize(fs);
        fs.Flush(true);
    }

    private static void UpdateLastRiffSize(FileStream fs)
    {
        if (!TryFindLastRiff(fs, out var riffOffset, out var error))
            throw new InvalidDataException(error);

        var newSize = fs.Length - (riffOffset + 8);
        if (newSize < 4 || newSize > uint.MaxValue)
            throw new InvalidDataException("AVI RIFF size is out of range.");

        Span<byte> size = stackalloc byte[4];
        BinaryIo.WriteU32Le(size, 0, (uint)newSize);
        fs.Position = riffOffset + 4;
        fs.Write(size);
    }

    private static bool TryFindLastRiff(FileStream fs, out long riffOffset, out string error)
    {
        riffOffset = 0;
        error = "";
        long offset = 0;
        var header = new byte[12];
        var found = false;

        while (offset + 12 <= fs.Length)
        {
            fs.Position = offset;
            fs.ReadExactly(header);
            if (!BinaryIo.FourCcEquals(header, 0, "RIFF"))
                break;
            var size = BinaryIo.ReadU32Le(header, 4);
            var end = offset + 8L + size;
            if (end > fs.Length + 1)
            {
                error = "The AVI RIFF size is invalid.";
                return false;
            }
            riffOffset = offset;
            found = true;
            offset = end + (end % 2);
            if (end >= fs.Length)
                break;
        }

        if (!found)
        {
            error = "The file is not an AVI container.";
            return false;
        }

        return true;
    }

    private static bool TryWalk(FileStream fs, out List<Chunk> chunks, out string error)
    {
        chunks = [];
        error = "";
        if (fs.Length < 12)
        {
            error = "The AVI file is truncated.";
            return false;
        }

        long offset = 0;
        var header = new byte[12];
        var chunkHeader = new byte[8];
        var sawRiff = false;

        while (offset + 12 <= fs.Length)
        {
            fs.Position = offset;
            fs.ReadExactly(header);
            if (!LooksLike(header) && !(sawRiff && BinaryIo.FourCcEquals(header, 0, "RIFF")))
            {
                if (!sawRiff)
                {
                    error = "The file is not an AVI container.";
                    return false;
                }
                break;
            }

            sawRiff = true;
            var riffSize = BinaryIo.ReadU32Le(header, 4);
            var riffEnd = Math.Min(fs.Length, offset + 8L + riffSize);
            long chunkOffset = offset + 12;

            while (chunkOffset + 8 <= riffEnd)
            {
                fs.Position = chunkOffset;
                fs.ReadExactly(chunkHeader);
                var id = BinaryIo.FourCc(chunkHeader, 0);
                var dataSize = BinaryIo.ReadU32Le(chunkHeader, 4);
                var padded = dataSize + (dataSize % 2);
                var total = 8L + padded;
                if (chunkOffset + 8 + dataSize > riffEnd)
                {
                    error = "The AVI chunk structure is invalid.";
                    return false;
                }

                chunks.Add(new Chunk(chunkOffset, id, chunkOffset + 8, (int)dataSize, total));
                chunkOffset += total;
            }

            offset = riffEnd + (riffEnd % 2);
            if (riffEnd >= fs.Length)
                break;
        }

        if (!sawRiff)
        {
            error = "The file is not an AVI container.";
            return false;
        }

        return true;
    }

    private static void CopyRange(FileStream input, FileStream output, long start, long count, byte[] buffer)
    {
        if (count <= 0)
            return;
        input.Position = start;
        var remaining = count;
        while (remaining > 0)
        {
            var toRead = (int)Math.Min(buffer.Length, remaining);
            var read = input.Read(buffer, 0, toRead);
            if (read <= 0)
                throw new EndOfStreamException();
            output.Write(buffer, 0, read);
            remaining -= read;
        }
    }

    private readonly record struct Chunk(long Offset, string Id, long DataOffset, int DataSize, long TotalSize);
}
