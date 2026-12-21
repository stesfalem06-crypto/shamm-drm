namespace Watermark.Core;

/// <summary>
/// Writes the mark as a Matroska Void element. Parsers skip Void, so the
/// file remains a normal MKV/WebM. Segment size is updated when that can
/// be done in place.
/// </summary>
internal static class EbmlMarker
{
    private const uint IdEbml = 0x1A45DFA3;
    private const uint IdSegment = 0x18538067;
    private const uint IdVoid = 0xEC;

    public static bool LooksLike(ReadOnlySpan<byte> header) =>
        header.Length >= 4 &&
        header[0] == 0x1A && header[1] == 0x45 && header[2] == 0xDF && header[3] == 0xA3;

    public static void Write(string path, byte[] envelope)
    {
        StripExistingMarks(path);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        AppendVoid(fs, envelope);
    }

    public static bool TryRead(string path, out byte[]? envelope, out bool slotPresent, out string error)
    {
        envelope = null;
        slotPresent = false;
        error = "";

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!TryFindMarkRanges(fs, out var ranges, out error))
            return false;

        foreach (var range in ranges)
        {
            slotPresent = true;
            var payload = new byte[range.DataSize];
            fs.Position = range.DataOffset;
            fs.ReadExactly(payload);
            if (MarkCrypto.LooksLikeEnvelope(payload))
            {
                envelope = payload;
                return true;
            }
        }

        if (slotPresent)
        {
            error = "The hidden code slot is present but unreadable.";
            return false;
        }

        return true;
    }

    private static void StripExistingMarks(string path)
    {
        List<MarkRange> ranges;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (!TryFindMarkRanges(fs, out ranges, out var error))
                throw new InvalidDataException(error);
        }

        if (ranges.Count == 0)
            return;

        ranges.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        var temp = path + ".shwm-tmp";
        try
        {
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long cursor = 0;
                var buffer = new byte[1024 * 1024];
                foreach (var range in ranges)
                {
                    CopyRange(input, output, cursor, range.Offset - cursor, buffer);
                    cursor = range.Offset + range.Size;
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
        RepairSegmentSize(rewritten);
    }

    private static void RepairSegmentSize(FileStream fs)
    {
        if (!TryReadSegment(fs, out var segment, out _))
            return;
        if (segment.UnknownSize)
            return;
        var actual = fs.Length - segment.DataStart;
        if (actual < 0)
            return;
        if (!CanWriteVintSize(segment.SizeWidth, (ulong)actual))
            return;
        WriteVintSize(fs, segment.SizeOffset, segment.SizeWidth, (ulong)actual);
    }

    private static void AppendVoid(FileStream fs, byte[] envelope)
    {
        if (!TryReadSegment(fs, out var segment, out var error))
            throw new InvalidDataException(error);

        var voidElement = BuildVoid(envelope);
        if (!segment.UnknownSize)
        {
            var newSize = (ulong)(fs.Length - segment.DataStart + voidElement.Length);
            if (CanWriteVintSize(segment.SizeWidth, newSize))
                WriteVintSize(fs, segment.SizeOffset, segment.SizeWidth, newSize);
        }

        fs.Position = fs.Length;
        fs.Write(voidElement);
        fs.Flush(true);
    }

    private static byte[] BuildVoid(byte[] envelope)
    {
        var sizeWidth = MinVintWidth((ulong)envelope.Length);
        var element = new byte[1 + sizeWidth + envelope.Length];
        element[0] = (byte)IdVoid;
        WriteVintSize(element.AsSpan(1, sizeWidth), (ulong)envelope.Length);
        envelope.CopyTo(element, 1 + sizeWidth);
        return element;
    }

    private static bool TryFindMarkRanges(FileStream fs, out List<MarkRange> ranges, out string error)
    {
        ranges = [];
        error = "";
        if (!TryReadElementHeader(fs, 0, fs.Length, out var ebml, out error))
            return false;
        if (ebml.Id != IdEbml)
        {
            error = "The file is not a Matroska/WebM container.";
            return false;
        }

        if (!TryReadSegment(fs, out var segment, out error))
            return false;

        var segmentEnd = segment.UnknownSize ? fs.Length : Math.Min(fs.Length, segment.DataStart + (long)segment.DataSize);
        if (!WalkForVoids(fs, segment.DataStart, segmentEnd, segment, ranges, out error))
            return false;

        if (!segment.UnknownSize && segmentEnd < fs.Length)
        {
            if (!WalkForVoids(fs, segmentEnd, fs.Length, segment, ranges, out error))
                return false;
        }

        return true;
    }

    private static bool WalkForVoids(FileStream fs, long start, long end, SegmentInfo segment, List<MarkRange> ranges, out string error)
    {
        error = "";
        long offset = start;
        while (offset < end)
        {
            if (offset + 2 > end)
            {
                error = "The Matroska file has a truncated element.";
                return false;
            }

            if (!TryReadElementHeader(fs, offset, end, out var element, out error))
                return false;

            if (element.Id == IdVoid && element.DataSize >= MarkCrypto.HeaderSize && element.DataSize < int.MaxValue)
            {
                var preview = new byte[MarkCrypto.HeaderSize];
                fs.Position = element.DataStart;
                fs.ReadExactly(preview);
                if (MarkCrypto.LooksLikeEnvelope(preview))
                {
                    ranges.Add(new MarkRange(
                        element.Offset,
                        element.TotalSize,
                        element.DataStart,
                        (int)element.DataSize,
                        segment.SizeOffset,
                        segment.SizeWidth,
                        segment.UnknownSize,
                        segment.DataStart));
                }
            }

            if (element.TotalSize <= 0)
            {
                error = "The Matroska element size is invalid.";
                return false;
            }

            offset += element.TotalSize;
        }

        return true;
    }

    private static bool TryReadSegment(FileStream fs, out SegmentInfo segment, out string error)
    {
        segment = default;
        if (!TryReadElementHeader(fs, 0, fs.Length, out var ebml, out error))
            return false;
        var next = ebml.Offset + ebml.TotalSize;
        if (!TryReadElementHeader(fs, next, fs.Length, out var seg, out error))
            return false;
        if (seg.Id != IdSegment)
        {
            error = "The Matroska file has no Segment element.";
            return false;
        }

        segment = new SegmentInfo(seg.SizeOffset, seg.SizeWidth, seg.UnknownSize, seg.DataStart, seg.DataSize);
        return true;
    }

    private static bool TryReadElementHeader(FileStream fs, long offset, long limit, out ElementHeader header, out string error)
    {
        header = default;
        error = "";
        if (offset >= limit)
        {
            error = "The Matroska file ended unexpectedly.";
            return false;
        }

        fs.Position = offset;
        var first = fs.ReadByte();
        if (first < 0)
        {
            error = "The Matroska file ended while reading an element ID.";
            return false;
        }

        var idWidth = VintWidth((byte)first);
        if (idWidth < 1 || idWidth > 4 || offset + idWidth > limit)
        {
            error = "The Matroska element ID is invalid.";
            return false;
        }

        Span<byte> idBytes = stackalloc byte[4];
        idBytes[0] = (byte)first;
        for (var i = 1; i < idWidth; i++)
        {
            var b = fs.ReadByte();
            if (b < 0)
            {
                error = "The Matroska file ended while reading an element ID.";
                return false;
            }
            idBytes[i] = (byte)b;
        }

        uint id = 0;
        for (var i = 0; i < idWidth; i++)
            id = (id << 8) | idBytes[i];

        var sizeFirst = fs.ReadByte();
        if (sizeFirst < 0)
        {
            error = "The Matroska file ended while reading an element size.";
            return false;
        }

        var sizeWidth = VintWidth((byte)sizeFirst);
        if (sizeWidth < 1 || sizeWidth > 8 || offset + idWidth + sizeWidth > limit)
        {
            error = "The Matroska element size is invalid.";
            return false;
        }

        ulong sizeValue = (ulong)((byte)sizeFirst & (0xFF >> sizeWidth));
        var unknown = sizeValue == (ulong)(0xFF >> sizeWidth);
        for (var i = 1; i < sizeWidth; i++)
        {
            var b = fs.ReadByte();
            if (b < 0)
            {
                error = "The Matroska file ended while reading an element size.";
                return false;
            }
            sizeValue = (sizeValue << 8) | (byte)b;
            if ((byte)b != 0xFF)
                unknown = false;
        }

        if (unknown)
        {
            // Unknown-size elements run to the parent end. Only Segment uses this in practice.
            var dataStartUnknown = offset + idWidth + sizeWidth;
            header = new ElementHeader(offset, id, offset + idWidth, sizeWidth, true, dataStartUnknown, (ulong)(limit - dataStartUnknown), limit - offset);
            return true;
        }

        var headerSize = idWidth + sizeWidth;
        var total = headerSize + (long)sizeValue;
        if (total < headerSize || offset + total > limit)
        {
            error = "The Matroska element extends past the end of its parent.";
            return false;
        }

        header = new ElementHeader(offset, id, offset + idWidth, sizeWidth, false, offset + headerSize, sizeValue, total);
        return true;
    }

    private static int VintWidth(byte first)
    {
        for (var i = 0; i < 8; i++)
        {
            if ((first & (0x80 >> i)) != 0)
                return i + 1;
        }
        return -1;
    }

    private static int MinVintWidth(ulong value)
    {
        for (var width = 1; width <= 8; width++)
        {
            var max = (1UL << (7 * width)) - 2; // all-ones is reserved for unknown size
            if (value <= max)
                return width;
        }
        throw new InvalidDataException("Matroska payload is too large.");
    }

    private static bool CanWriteVintSize(int width, ulong value)
    {
        if (width < 1 || width > 8)
            return false;
        var max = (1UL << (7 * width)) - 2;
        return value <= max;
    }

    private static void WriteVintSize(FileStream fs, long offset, int width, ulong value)
    {
        Span<byte> bytes = stackalloc byte[8];
        WriteVintSize(bytes[..width], value);
        fs.Position = offset;
        fs.Write(bytes[..width]);
    }

    private static void WriteVintSize(Span<byte> dest, ulong value)
    {
        var width = dest.Length;
        for (var i = width - 1; i >= 0; i--)
        {
            dest[i] = (byte)(value & 0xFF);
            value >>= 8;
        }
        dest[0] |= (byte)(0x80 >> (width - 1));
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

    private readonly record struct ElementHeader(
        long Offset,
        uint Id,
        long SizeOffset,
        int SizeWidth,
        bool UnknownSize,
        long DataStart,
        ulong DataSize,
        long TotalSize);

    private readonly record struct SegmentInfo(
        long SizeOffset,
        int SizeWidth,
        bool UnknownSize,
        long DataStart,
        ulong DataSize);

    private readonly record struct MarkRange(
        long Offset,
        long Size,
        long DataOffset,
        int DataSize,
        long SegmentSizeOffset,
        int SegmentSizeWidth,
        bool SegmentUnknownSize,
        long SegmentDataStart);
}
