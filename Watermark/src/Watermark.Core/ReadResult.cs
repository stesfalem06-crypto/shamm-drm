namespace Watermark.Core;

public enum ReadStatus
{
    Found,
    NoCode,
    Damaged,
    Unsupported
}

public sealed class ReadResult
{
    public required string Path { get; init; }
    public required ReadStatus Status { get; init; }
    public string Message { get; init; } = "";
    public MarkPayload? Payload { get; init; }

    public static ReadResult Found(string path, MarkPayload payload) => new()
    {
        Path = path,
        Status = ReadStatus.Found,
        Message = "Valid shop code found.",
        Payload = payload
    };

    public static ReadResult NoCode(string path) => new()
    {
        Path = path,
        Status = ReadStatus.NoCode,
        Message = "No code."
    };

    public static ReadResult Damaged(string path, string detail) => new()
    {
        Path = path,
        Status = ReadStatus.Damaged,
        Message = string.IsNullOrWhiteSpace(detail) ? "Code damaged." : "Code damaged. " + detail
    };

    public static ReadResult Unsupported(string path, string detail) => new()
    {
        Path = path,
        Status = ReadStatus.Unsupported,
        Message = detail
    };
}
