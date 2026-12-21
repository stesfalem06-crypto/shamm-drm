namespace Watermark.Core;

/// <summary>
/// Writes the mark as a trailing ISO BMFF uuid box. Players skip unknown
/// uuid boxes by size, so playback, duration and samples stay unchanged.
/// The box is appended at the end so sniffers still see ftyp/moov first.
/// </summary>
internal static class IsoBmffMarker
{
    // Fixed vendor UUID for this app. Not a secret; the payload is encrypted.
    public static readonly byte[] UserType =
    [
        0x6d, 0x8f, 0x1c, 0x2a, 0x9b, 0x47, 0x4e, 0x10,
        0x8c, 0x3d, 0x5a, 0x91, 0xe7, 0xb2, 0x04, 0x6f
    ];

    public static bool LooksLike(ReadOnlySpan<byte> header)
    {
        if (header.Length < 8)
            return false;
        var type = BinaryIo.FourCc(header, 4);
        return type is "ftyp" or "moov" or "mdat" or "free" or "skip" or "wide" or "uuid" or "meta" or "moof";
    }

    public static void Write(string path, byte[] envelope)
    {
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            PrepareForAppend(fs);

        StripExistingMarks(path);

        using (var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            PrepareForAppend(fs);
            AppendUuid(fs, envelope);
        }
    }

    public static bool TryRead(string path, out byte[]? envelope, out bool slotPresent, out string error)
    {
        envelope = null;
        slotPresent = false;
        error = "";

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!TryWalk(fs, out var boxes, out error))
            return false;

        foreach (var box in boxes)
        {
            if (box.Type != "uuid" || box.UserType is null)
                continue;
            if (!box.UserType.AsSpan().SequenceEqual(UserType))
                continue;

            slotPresent = true;
            var payload = ReadBoxPayload(fs, box);
            if (MarkCrypto.LooksLikeEnvelope(payload))
            {
                envelope = payload;
                return true;
            }

            error = "The hidden code slot is present but unreadable.";
            return false;
        }

        return true;
    }

    private static void PrepareForAppend(FileStream fs)
    {
        if (!TryWalk(fs, out var boxes, out var error))
            throw new InvalidDataException(error);
        if (boxes.Count == 0)
            throw new InvalidDataException("The MP4/MOV file has no boxes.");

        var last = boxes[^1];
        if (!last.SizeWasZero)
            return;

        var actual = fs.Length - last.Offset;
        if (actual < last.HeaderSize)
            throw new InvalidDataException("The last MP4 box is truncated.");

        if (last.HeaderSize == 8)
        {
            if (actual > uint.MaxValue)
            {
                ConvertLastBoxToLargeSize(fs, last, actual);
                return;
            }

            Span<byte> sizeBytes = stackalloc byte[4];
            BinaryIo.WriteU32Be(sizeBytes, 0, (uint)actual);
            fs.Position = last.Offset;
            fs.Write(sizeBytes);
            return;
        }

        Span<byte> large = stackalloc byte[8];
        BinaryIo.WriteU64Be(large, 0, (ulong)actual);
        fs.Position = last.Offset + 8;
        fs.Write(large);
    }

    private static void ConvertLastBoxToLargeSize(FileStream fs, Box last, long actual)
    {
        if (last.Type != "mdat")
            throw new InvalidDataException("Cannot extend a non-mdat size-0 box larger than 4 GB.");

        // Shift payload 8 bytes forward from the end so the header can grow in place.
        var payloadStart = last.Offset + 8;
        var payloadLen = actual - 8;
        fs.SetLength(fs.Length + 8);
        ShiftForward(fs, payloadStart, payloadLen, 8);

        Span<byte> header = stackalloc byte[16];
        BinaryIo.WriteU32Be(header, 0, 1);
        header[4] = (byte)'m';
        header[5] = (byte)'d';
        header[6] = (byte)'a';
        header[7] = (byte)'t';
        BinaryIo.WriteU64Be(header, 8, (ulong)(16 + payloadLen));
        fs.Position = last.Offset;
        fs.Write(header);

        PatchChunkOffsets(fs, payloadStart, 8);
    }

    private static void ShiftForward(FileStream fs, long start, long length, int delta)
    {
        const int bufSize = 1024 * 1024;
        var buffer = new byte[bufSize];
        var remaining = length;
        while (remaining > 0)
        {
            var chunk = (int)Math.Min(bufSize, remaining);
            var src = start + remaining - chunk;
            fs.Position = src;
            fs.ReadExactly(buffer.AsSpan(0, chunk));
            fs.Position = src + delta;
            fs.Write(buffer, 0, chunk);
            remaining -= chunk;
        }
    }

    private static void PatchChunkOffsets(FileStream fs, long mediaStart, int delta)
    {
        if (!TryWalk(fs, out var boxes, out var error))
            throw new InvalidDataException(error);

        foreach (var box in boxes)
        {
            if (box.Type == "moov")
                PatchChunkOffsetsRecursive(fs, box.Offset + box.HeaderSize, box.Offset + box.Size, mediaStart, delta);
        }
    }

    private static void PatchChunkOffsetsRecursive(FileStream fs, long start, long end, long mediaStart, int delta)
    {
        long offset = start;
        var header = new byte[16];
        while (offset + 8 <= end)
        {
            fs.Position = offset;
            fs.ReadExactly(header.AsSpan(0, 8));
            uint size32 = BinaryIo.ReadU32Be(header, 0);
            var type = BinaryIo.FourCc(header, 4);
            int headerSize = 8;
            long size = size32;
            if (size32 == 1)
            {
                fs.ReadExactly(header.AsSpan(8, 8));
                size = (long)BinaryIo.ReadU64Be(header, 8);
                headerSize = 16;
            }
            else if (size32 == 0)
            {
                size = end - offset;
            }

            if (size < headerSize || offset + size > end)
                break;

            if (type is "trak" or "mdia" or "minf" or "stbl")
                PatchChunkOffsetsRecursive(fs, offset + headerSize, offset + size, mediaStart, delta);
            else if (type == "stco")
                PatchStco(fs, offset, size, headerSize, mediaStart, delta, wide: false);
            else if (type == "co64")
                PatchStco(fs, offset, size, headerSize, mediaStart, delta, wide: true);

            offset += size;
        }
    }

    private static void PatchStco(FileStream fs, long boxOffset, long boxSize, int header, long mediaStart, int delta, bool wide)
    {
        var table = boxOffset + header;
        if (table + 8 > boxOffset + boxSize)
            return;

        Span<byte> meta = stackalloc byte[8];
        fs.Position = table;
        fs.ReadExactly(meta);
        var count = BinaryIo.ReadU32Be(meta, 4);
        var entrySize = wide ? 8 : 4;
        var entries = table + 8;
        Span<byte> entry = stackalloc byte[8];

        for (uint i = 0; i < count; i++)
        {
            var pos = entries + i * entrySize;
            if (pos + entrySize > boxOffset + boxSize)
                break;
            fs.Position = pos;
            fs.ReadExactly(entry[..entrySize]);
            if (wide)
            {
                var value = BinaryIo.ReadU64Be(entry, 0);
                if ((long)value >= mediaStart)
                {
                    BinaryIo.WriteU64Be(entry, 0, value + (ulong)delta);
                    fs.Position = pos;
                    fs.Write(entry[..8]);
                }
            }
            else
            {
                var value = BinaryIo.ReadU32Be(entry, 0);
                if (value >= mediaStart)
                {
                    BinaryIo.WriteU32Be(entry, 0, value + (uint)delta);
                    fs.Position = pos;
                    fs.Write(entry[..4]);
                }
            }
        }
    }

    private static void StripExistingMarks(string path)
    {
        List<Box> marks;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (!TryWalk(fs, out var boxes, out var error))
                throw new InvalidDataException(error);
            marks = boxes.Where(b => b.Type == "uuid" && b.UserType is not null && b.UserType.AsSpan().SequenceEqual(UserType)).ToList();
            if (marks.Count == 1 && marks[0].Offset + marks[0].Size == fs.Length)
            {
                fs.Close();
                using var rw = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                rw.SetLength(marks[0].Offset);
                return;
            }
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
                foreach (var mark in marks.OrderBy(m => m.Offset))
                {
                    CopyRange(input, output, cursor, mark.Offset - cursor, buffer);
                    cursor = mark.Offset + mark.Size;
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
    }

    private static void AppendUuid(FileStream fs, byte[] envelope)
    {
        var payloadLen = UserType.Length + envelope.Length;
        var boxSize = 8 + payloadLen;
        var box = new byte[boxSize];
        BinaryIo.WriteU32Be(box, 0, (uint)boxSize);
        box[4] = (byte)'u';
        box[5] = (byte)'u';
        box[6] = (byte)'i';
        box[7] = (byte)'d';
        UserType.CopyTo(box, 8);
        envelope.CopyTo(box, 8 + UserType.Length);

        fs.Position = fs.Length;
        fs.Write(box);
        fs.Flush(true);
    }

    private static byte[] ReadBoxPayload(FileStream fs, Box box)
    {
        var payloadOffset = box.Offset + box.HeaderSize + UserType.Length;
        var payloadLen = (int)(box.Size - box.HeaderSize - UserType.Length);
        if (payloadLen <= 0)
            return [];
        var payload = new byte[payloadLen];
        fs.Position = payloadOffset;
        fs.ReadExactly(payload);
        return payload;
    }

    private static bool TryWalk(FileStream fs, out List<Box> boxes, out string error)
    {
        boxes = [];
        error = "";
        fs.Position = 0;
        var length = fs.Length;
        long offset = 0;
        var header = new byte[16];

        while (offset + 8 <= length)
        {
            fs.Position = offset;
            if (fs.Read(header, 0, 8) != 8)
            {
                error = "The MP4/MOV file ended while reading a box header.";
                return false;
            }

            uint size32 = BinaryIo.ReadU32Be(header, 0);
            var type = BinaryIo.FourCc(header, 4);
            int headerSize = 8;
            long size = size32;
            var sizeWasZero = false;
            byte[]? userType = null;

            if (size32 == 1)
            {
                if (offset + 16 > length || fs.Read(header, 8, 8) != 8)
                {
                    error = "The MP4/MOV file has a truncated 64-bit box size.";
                    return false;
                }
                size = (long)BinaryIo.ReadU64Be(header, 8);
                headerSize = 16;
            }
            else if (size32 == 0)
            {
                size = length - offset;
                sizeWasZero = true;
            }

            if (size < headerSize || offset + size > length)
            {
                error = "The MP4/MOV box structure is invalid.";
                return false;
            }

            if (type == "uuid")
            {
                if (size < headerSize + 16)
                {
                    error = "The MP4/MOV file has a truncated uuid box.";
                    return false;
                }
                userType = new byte[16];
                fs.Position = offset + headerSize;
                fs.ReadExactly(userType);
            }

            boxes.Add(new Box(offset, size, headerSize, type, sizeWasZero, userType));
            offset += size;
        }

        if (offset != length)
        {
            error = "The MP4/MOV file has trailing bytes that are not a complete box.";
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

    private readonly record struct Box(long Offset, long Size, int HeaderSize, string Type, bool SizeWasZero, byte[]? UserType);
}
