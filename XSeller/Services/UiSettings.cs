using System.IO;
using System.Text.Json;

namespace XSeller.Services;

/// <summary>
/// Persisted Everything-style window state: dashboard, search toggles, filter,
/// bookmarks, column widths. Dashboard starts collapsed so the window opens
/// looking like Search Everything.
/// </summary>
public sealed class UiSettings
{
    public const int CurrentVersion = 1;

    public static string StorePath => Path.Combine(FirstRunBootstrap.DocsRoot, "ui-settings.json");

    public int Version { get; set; } = CurrentVersion;
    public bool DashboardOpen { get; set; }
    public bool RefuseUnsigned { get; set; }
    public static bool RefuseUnsignedPackages { get; set; }
    public bool FiltersVisible { get; set; } = true;
    public bool StatusBarVisible { get; set; } = true;
    public bool PreviewVisible { get; set; }
    public string Filter { get; set; } = "Everything";
    public SearchOptions Search { get; set; } = new();
    public List<ShopBookmark> Bookmarks { get; set; } = new();
    public double DashboardWidth { get; set; } = 340;
    public string SortColumn { get; set; } = "Name";
    public bool SortDescending { get; set; }

    public sealed class ShopBookmark
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static UiSettings Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return SeedDefaults();
            var loaded = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(StorePath));
            if (loaded == null) return SeedDefaults();
            loaded.Search ??= new SearchOptions();
            loaded.Bookmarks ??= new List<ShopBookmark>();
            if (string.IsNullOrWhiteSpace(loaded.Filter)) loaded.Filter = "Everything";
            if (loaded.DashboardWidth < 240) loaded.DashboardWidth = 340;
            RefuseUnsignedPackages = loaded.RefuseUnsigned;
            return loaded;
        }
        catch
        {
            return SeedDefaults();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(FirstRunBootstrap.DocsRoot);
            Version = CurrentVersion;
            Search ??= new SearchOptions();
            Bookmarks ??= new List<ShopBookmark>();
            var tmp = StorePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
            File.Copy(tmp, StorePath, overwrite: true);
            try { File.Delete(tmp); } catch { }
        }
        catch { /* disk full / ACL — UI still works in-session */ }
    }

    public static UiSettings SeedDefaults()
    {
        var s = new UiSettings();
        void Add(string name, string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { path = Path.GetFullPath(path); } catch { return; }
            if (!Directory.Exists(path)) return;
            if (s.Bookmarks.Any(b => string.Equals(b.Path, path, StringComparison.OrdinalIgnoreCase))) return;
            s.Bookmarks.Add(new ShopBookmark { Name = name, Path = path });
        }
        Add("Library", FirstRunBootstrap.LibraryDir);
        Add("Plain", FirstRunBootstrap.PlainDir);
        Add("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        Add("Downloads", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        Add("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        return s;
    }
}
