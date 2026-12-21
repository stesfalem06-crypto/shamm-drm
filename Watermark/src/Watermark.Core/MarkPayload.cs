using System.Text.Json.Serialization;

namespace Watermark.Core;

public sealed class MarkPayload
{
    [JsonPropertyName("v")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("shop")]
    public string Shop { get; set; } = "";

    [JsonPropertyName("movie")]
    public string Movie { get; set; } = "";

    [JsonPropertyName("markedAt")]
    public string MarkedAtUtc { get; set; } = "";

    [JsonPropertyName("bytes")]
    public long SourceBytes { get; set; }

    [JsonPropertyName("container")]
    public string Container { get; set; } = "";
}
