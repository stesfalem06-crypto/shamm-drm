using System.Buffers.Binary;

namespace Watermark.Core;

internal static class BinaryIo
{
    public static uint ReadU32Be(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));

    public static ulong ReadU64Be(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt64BigEndian(data.Slice(offset, 8));

    public static uint ReadU32Le(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));

    public static void WriteU32Be(Span<byte> data, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32BigEndian(data.Slice(offset, 4), value);

    public static void WriteU64Be(Span<byte> data, int offset, ulong value) =>
        BinaryPrimitives.WriteUInt64BigEndian(data.Slice(offset, 8), value);

    public static void WriteU32Le(Span<byte> data, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.Slice(offset, 4), value);

    public static string FourCc(ReadOnlySpan<byte> data, int offset) =>
        System.Text.Encoding.ASCII.GetString(data.Slice(offset, 4));

    public static bool FourCcEquals(ReadOnlySpan<byte> data, int offset, string fourCc) =>
        data.Length >= offset + 4 &&
        data[offset] == (byte)fourCc[0] &&
        data[offset + 1] == (byte)fourCc[1] &&
        data[offset + 2] == (byte)fourCc[2] &&
        data[offset + 3] == (byte)fourCc[3];
}
