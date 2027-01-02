using System.IO;

namespace XSeller.Models;

/// <summary>
/// Unified row in the Everything-style index: encrypted DRM packages and
/// plain media (video, PDF, image, exe) the shop can send freely.
/// </summary>
public class LibraryItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string? MetaPath { get; set; }
    public bool IsEncrypted { get; set; }
    /// <summary>True when this row is a directory, not a file.</summary>
    public bool IsFolder { get; set; }
    public MediaKind Kind { get; set; } = MediaKind.Other;
    public int TokenPrice { get; set; }
    public string DistributorCode { get; set; } = "";
    public int PriceTier { get; set; }
    public string? MetaError { get; set; }
    public bool IsVertical { get; set; }
    public long SizeBytes { get; set; }
    public DateTime IndexedAtUtc { get; set; } = DateTime.UtcNow;
    public string? IvBase64 { get; set; }
    public string? WrappedContentKeyForShopsBase64 { get; set; }
    public string? PosterBase64 { get; set; }
    /// <summary>Protected payload type from .shammmeta: null = video, "pdf" = PDF.</summary>
    public string? ContentType { get; set; }
    public bool IsProtectedPdf => IsEncrypted && string.Equals(ContentType, "pdf", StringComparison.OrdinalIgnoreCase);
    public DateTime ModifiedUtc { get; set; }

    /// <summary>Visible result text: file name or folder name only (never a path).</summary>
    public string Name => _name ??= DisplayName();
    private string? _name;

    /// <summary>Containing folder. Kept for tooltips / status, not shown as result text.</summary>
    public string Folder => Path.GetDirectoryName(FilePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? "";

    /// <summary>Full path for hover tooltip and the status bar.</summary>
    public string PathTooltip => FilePath;

    /// <summary>Cache key for the Windows shell icon (extension or folder).</summary>
    public string IconKey => IsFolder ? ":folder:" : (System.IO.Path.GetExtension(FilePath) ?? "").ToLowerInvariant();

    public string TypeLabel => IsFolder ? "Folder"
        : IsEncrypted ? "Protected (" + FormatLabel + ")"
        : Kind == MediaKind.Other ? FormatLabel + " file" : FormatLabel + " " + KindLabel;

    public string ModifiedLabel => ModifiedUtc == default ? "" : ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string KindLabel => IsFolder ? "Folder" : Kind switch
    {
        MediaKind.Protected => "Protected",
        MediaKind.Video => "Video",
        MediaKind.Pdf => "PDF",
        MediaKind.Image => "Image",
        MediaKind.Exe => "Exe",
        MediaKind.Audio => "Audio",
        _ => "File",
    };

    public string FormatLabel
    {
        get
        {
            if (IsFolder) return "Folder";
            if (IsEncrypted)
                return IsProtectedPdf ? "PDF" : IsVertical ? "Reels" : "DRM";
            var ext = Path.GetExtension(FilePath);
            if (string.IsNullOrEmpty(ext)) return KindLabel;
            return ext.TrimStart('.').ToUpperInvariant();
        }
    }

    public string SizeLabel => IsFolder ? "" :
        SizeBytes >= 1_073_741_824 ? $"{SizeBytes / 1_073_741_824.0:0.0} GB" :
        SizeBytes >= 1_048_576 ? $"{SizeBytes / 1_048_576.0:0.0} MB" :
        SizeBytes >= 1024 ? $"{SizeBytes / 1024.0:0} KB" : $"{SizeBytes} B";

    /// <summary>Precomputed lowercase haystack for instant substring search.</summary>
    public string SearchBlob { get; set; } = "";

    /// <summary>
    /// Last path segment only. Drive roots ("C:\") keep the root text so the
    /// row is never blank. Protected titles that themselves look like a path
    /// are reduced to the file/folder name.
    /// </summary>
    public static string FileOrFolderName(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        if (!string.IsNullOrEmpty(name)) return name;
        // Path.GetFileName is empty for roots such as "C:\".
        return trimmed.Length > 0 ? trimmed : path;
    }

    private string DisplayName()
    {
        if (IsEncrypted)
        {
            var title = Title ?? "";
            if (title.IndexOfAny(['\\', '/']) >= 0) return FileOrFolderName(title);
            if (!string.IsNullOrWhiteSpace(title)) return title;
        }
        return FileOrFolderName(FilePath);
    }

    public VideoMetadata? ToMetadata()
    {
        if (!IsEncrypted) return null;
        return new VideoMetadata
        {
            VideoId = Id,
            Title = Title,
            TokenPrice = TokenPrice,
            DistributorCode = DistributorCode,
            PriceTier = PriceTier,
            IsVertical = IsVertical,
            IvBase64 = IvBase64 ?? "",
            WrappedContentKeyForShopsBase64 = WrappedContentKeyForShopsBase64 ?? "",
            PosterBase64 = string.IsNullOrWhiteSpace(PosterBase64) ? null : PosterBase64,
            ContentType = string.IsNullOrWhiteSpace(ContentType) ? null : ContentType,
        };
    }
}
