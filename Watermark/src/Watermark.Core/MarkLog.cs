using System.Text;
using System.Text.Json;

namespace Watermark.Core;

public sealed class MarkLogEntry
{
    public string MarkedAtUtc { get; set; } = "";
    public string Shop { get; set; } = "";
    public string Movie { get; set; } = "";
    public string SourcePath { get; set; } = "";
    public string OutputPath { get; set; } = "";
    public long Bytes { get; set; }
}

public sealed class MarkLog
{
    private readonly string _path;
    private readonly object _gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public MarkLog(string path)
    {
        _path = path;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
    }

    public void Append(MarkLogEntry entry)
    {
        var line = JsonSerializer.Serialize(entry, JsonOptions);
        lock (_gate)
            File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
    }

    public IReadOnlyList<MarkLogEntry> ReadAll()
    {
        if (!File.Exists(_path))
            return [];

        var list = new List<MarkLogEntry>();
        foreach (var line in File.ReadAllLines(_path))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            try
            {
                var entry = JsonSerializer.Deserialize<MarkLogEntry>(line);
                if (entry is not null)
                    list.Add(entry);
            }
            catch (JsonException)
            {
                // Skip a damaged line rather than losing the rest of the log.
            }
        }
        return list;
    }

    public void ExportCsv(string csvPath)
    {
        var rows = ReadAll();
        using var writer = new StreamWriter(csvPath, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.WriteLine("MarkedAtUtc,Shop,Movie,SourcePath,OutputPath,Bytes");
        foreach (var row in rows)
        {
            writer.WriteLine(string.Join(",",
                Csv(row.MarkedAtUtc),
                Csv(row.Shop),
                Csv(row.Movie),
                Csv(row.SourcePath),
                Csv(row.OutputPath),
                row.Bytes.ToString()));
        }
    }

    public static void ExportReadResults(string csvPath, IEnumerable<ReadResult> results)
    {
        using var writer = new StreamWriter(csvPath, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.WriteLine("File,Status,Shop,Movie,MarkedAtUtc,Message");
        foreach (var result in results)
        {
            writer.WriteLine(string.Join(",",
                Csv(result.Path),
                Csv(StatusLabel(result.Status)),
                Csv(result.Payload?.Shop ?? ""),
                Csv(result.Payload?.Movie ?? ""),
                Csv(result.Payload?.MarkedAtUtc ?? ""),
                Csv(result.Message)));
        }
    }

    public static string StatusLabel(ReadStatus status) => status switch
    {
        ReadStatus.Found => "Found",
        ReadStatus.NoCode => "No code",
        ReadStatus.Damaged => "Code damaged",
        ReadStatus.Unsupported => "Unsupported",
        _ => status.ToString()
    };

    private static string Csv(string value)
    {
        value ??= "";
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }
}
