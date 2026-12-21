namespace Watermark.Core;

public sealed class MarkProgress
{
    public int Completed { get; init; }
    public int Total { get; init; }
    public string CurrentFile { get; init; } = "";
    public string Shop { get; init; } = "";
    public string Status { get; init; } = "";
}

public sealed class MarkEngine
{
    private readonly byte[] _key;
    private readonly MarkLog? _log;

    public MarkEngine(byte[] key, MarkLog? log = null)
    {
        if (key.Length != MarkCrypto.KeySize)
            throw new ArgumentException("Watermark key must be 32 bytes.", nameof(key));
        _key = key;
        _log = log;
    }

    public async Task MarkAsync(
        IReadOnlyList<string> sources,
        IReadOnlyList<string> shops,
        string outputRoot,
        IProgress<MarkProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (sources.Count == 0)
            throw new InvalidOperationException("Pick at least one video.");
        if (shops.Count == 0)
            throw new InvalidOperationException("Add at least one shop name.");

        Directory.CreateDirectory(outputRoot);
        var total = sources.Count * shops.Count;
        var completed = 0;

        foreach (var shop in shops)
        {
            var shopFolder = Path.Combine(outputRoot, VideoFiles.SanitizeShopFolder(shop));
            Directory.CreateDirectory(shopFolder);

            foreach (var source in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetFileName(source);
                var dest = UniquePath(Path.Combine(shopFolder, relative));

                progress?.Report(new MarkProgress
                {
                    Completed = completed,
                    Total = total,
                    CurrentFile = source,
                    Shop = shop,
                    Status = $"Marking {Path.GetFileName(source)} for {shop}"
                });

                await Task.Run(() => MarkOne(source, dest, shop), cancellationToken).ConfigureAwait(false);
                completed++;

                progress?.Report(new MarkProgress
                {
                    Completed = completed,
                    Total = total,
                    CurrentFile = dest,
                    Shop = shop,
                    Status = $"Wrote {dest}"
                });
            }
        }
    }

    public void MarkOne(string source, string dest, string shop)
    {
        var kind = ContainerMarker.Detect(source);
        if (kind == "unknown")
            throw new NotSupportedException($"Unsupported video container: {source}");

        var destDir = Path.GetDirectoryName(dest);
        if (!string.IsNullOrEmpty(destDir))
            Directory.CreateDirectory(destDir);

        CopyFile(source, dest);

        var info = new FileInfo(source);
        var payload = new MarkPayload
        {
            Version = 1,
            Shop = shop.Trim(),
            Movie = Path.GetFileName(source),
            MarkedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            SourceBytes = info.Length,
            Container = kind
        };

        var envelope = MarkCrypto.Seal(_key, payload);
        ContainerMarker.WriteEnvelope(dest, envelope);

        _log?.Append(new MarkLogEntry
        {
            MarkedAtUtc = payload.MarkedAtUtc,
            Shop = payload.Shop,
            Movie = payload.Movie,
            SourcePath = Path.GetFullPath(source),
            OutputPath = Path.GetFullPath(dest),
            Bytes = new FileInfo(dest).Length
        });
    }

    public ReadResult ReadOne(string path) => ContainerMarker.Read(path, _key);

    public IReadOnlyList<ReadResult> ReadMany(IEnumerable<string> paths, IProgress<MarkProgress>? progress, CancellationToken cancellationToken)
    {
        var list = paths.ToList();
        var results = new List<ReadResult>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new MarkProgress
            {
                Completed = i,
                Total = list.Count,
                CurrentFile = list[i],
                Status = "Reading " + Path.GetFileName(list[i])
            });
            results.Add(ReadOne(list[i]));
        }

        progress?.Report(new MarkProgress
        {
            Completed = list.Count,
            Total = list.Count,
            Status = "Finished reading."
        });
        return results;
    }

    private static void CopyFile(string source, string dest)
    {
        const int bufferSize = 1024 * 1024;
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan);
        using var output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, FileOptions.SequentialScan);
        input.CopyTo(output, bufferSize);
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path))
            return path;
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; i < 10000; i++)
        {
            var candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(candidate))
                return candidate;
        }
        return Path.Combine(dir, $"{name}-{Guid.NewGuid():N}{ext}");
    }
}
