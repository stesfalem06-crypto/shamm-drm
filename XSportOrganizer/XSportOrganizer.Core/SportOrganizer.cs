namespace XSportOrganizer.Core;

public enum OrganizeMode
{
    Copy,
    Move
}

public sealed class OrganizeRequest
{
    public required string SourcePath { get; init; }
    public required SportCategory Category { get; init; }
    public required SportLeague League { get; init; }
}

public sealed class OrganizeItemResult
{
    public required string SourcePath { get; init; }
    public string? DestinationPath { get; init; }
    public required string Status { get; init; }
    public string? Error { get; init; }
    public bool CollisionRenamed { get; init; }
}

public sealed class UndoEntry
{
    public required OrganizeMode Mode { get; init; }
    public required string SourcePath { get; init; }
    public required string DestinationPath { get; init; }
}

public sealed class OrganizeBatchResult
{
    public List<OrganizeItemResult> Items { get; } = [];
    public List<UndoEntry> UndoLog { get; } = [];
    public int Succeeded => Items.Count(i => i.Status is "copied" or "moved" or "skipped-already");
    public int Failed => Items.Count(i => i.Status == "error");
    public int Collisions => Items.Count(i => i.CollisionRenamed);
}

public static class SportOrganizer
{
    public static OrganizeBatchResult Run(
        IReadOnlyList<OrganizeRequest> requests,
        string outputRoot,
        OrganizeMode mode,
        IProgress<(int Done, int Total, string File)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(outputRoot))
            throw new ArgumentException("Choose an output folder first.", nameof(outputRoot));

        var result = new OrganizeBatchResult();
        var total = requests.Count;
        var done = 0;

        foreach (var request in requests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            done++;
            progress?.Report((done, total, Path.GetFileName(request.SourcePath)));

            try
            {
                result.Items.Add(OrganizeOne(request, outputRoot, mode, result.UndoLog));
            }
            catch (Exception ex)
            {
                result.Items.Add(new OrganizeItemResult
                {
                    SourcePath = request.SourcePath,
                    Status = "error",
                    Error = ex.Message
                });
            }
        }

        return result;
    }

    public static void Undo(IReadOnlyList<UndoEntry> log)
    {
        for (var i = log.Count - 1; i >= 0; i--)
        {
            var entry = log[i];
            if (entry.Mode == OrganizeMode.Copy)
            {
                if (File.Exists(entry.DestinationPath))
                    File.Delete(entry.DestinationPath);
                TryDeleteEmptyParents(entry.DestinationPath);
            }
            else
            {
                if (!File.Exists(entry.DestinationPath))
                    continue;
                var sourceDir = Path.GetDirectoryName(entry.SourcePath);
                if (!string.IsNullOrEmpty(sourceDir))
                    Directory.CreateDirectory(sourceDir);
                if (File.Exists(entry.SourcePath))
                    throw new IOException("Cannot undo move because the original path is occupied: " + entry.SourcePath);
                File.Move(entry.DestinationPath, entry.SourcePath);
                TryDeleteEmptyParents(entry.DestinationPath);
            }
        }
    }

    public static string UniqueDestination(string desiredPath)
    {
        if (!File.Exists(desiredPath) && !Directory.Exists(desiredPath))
            return desiredPath;

        var dir = Path.GetDirectoryName(desiredPath) ?? "";
        var stem = Path.GetFileNameWithoutExtension(desiredPath);
        var ext = Path.GetExtension(desiredPath);
        for (var n = 2; n < 10000; n++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return candidate;
        }
        throw new IOException("Could not find a free file name for " + desiredPath);
    }

    private static OrganizeItemResult OrganizeOne(
        OrganizeRequest request,
        string outputRoot,
        OrganizeMode mode,
        List<UndoEntry> undoLog)
    {
        if (!File.Exists(request.SourcePath))
        {
            return new OrganizeItemResult
            {
                SourcePath = request.SourcePath,
                Status = "error",
                Error = "Source file is missing."
            };
        }

        var desired = SportPaths.DestinationPath(
            outputRoot,
            Path.GetFileName(request.SourcePath),
            request.Category,
            request.League);

        var sourceFull = Path.GetFullPath(request.SourcePath);
        var desiredFull = Path.GetFullPath(desired);

        if (string.Equals(sourceFull, desiredFull, StringComparison.OrdinalIgnoreCase))
        {
            return new OrganizeItemResult
            {
                SourcePath = request.SourcePath,
                DestinationPath = desiredFull,
                Status = "skipped-already"
            };
        }

        Directory.CreateDirectory(Path.GetDirectoryName(desiredFull)!);

        var dest = desiredFull;
        var collided = false;
        if (File.Exists(dest) || Directory.Exists(dest))
        {
            dest = UniqueDestination(desiredFull);
            collided = true;
        }

        if (mode == OrganizeMode.Copy)
        {
            File.Copy(sourceFull, dest, overwrite: false);
        }
        else
        {
            MoveFile(sourceFull, dest);
        }

        undoLog.Add(new UndoEntry
        {
            Mode = mode,
            SourcePath = sourceFull,
            DestinationPath = dest
        });

        return new OrganizeItemResult
        {
            SourcePath = request.SourcePath,
            DestinationPath = dest,
            Status = mode == OrganizeMode.Copy ? "copied" : "moved",
            CollisionRenamed = collided
        };
    }

    private static void MoveFile(string source, string dest)
    {
        try
        {
            File.Move(source, dest);
        }
        catch (IOException)
        {
            File.Copy(source, dest, overwrite: false);
            File.Delete(source);
        }
    }

    private static void TryDeleteEmptyParents(string filePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            while (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                if (Directory.EnumerateFileSystemEntries(dir).Any())
                    break;
                var name = Path.GetFileName(dir);
                Directory.Delete(dir);
                if (name.Equals("Sport", StringComparison.OrdinalIgnoreCase))
                    break;
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch
        {
            // Empty-folder cleanup is best-effort.
        }
    }
}
