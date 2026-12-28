using System.IO;
using System.Text.Json;

namespace XSeller.Services;

/// <summary>
/// Shop-configured offline Trailers folder and Sport pack folder.
/// Defaults live under Documents\XSeller so a shop can drop files in with no setup.
/// </summary>
public static class PackRootsStore
{
    public static string StorePath => Path.Combine(FirstRunBootstrap.DocsRoot, "pack-roots.json");
    public static string DefaultTrailersDir => Path.Combine(FirstRunBootstrap.DocsRoot, "Trailers");
    public static string DefaultSportDir => Path.Combine(FirstRunBootstrap.DocsRoot, "Sport");

    public sealed class PackRoots
    {
        public string TrailersDir { get; set; } = DefaultTrailersDir;
        public string SportDir { get; set; } = DefaultSportDir;
    }

    public static PackRoots Load()
    {
        try
        {
            if (File.Exists(StorePath))
            {
                var loaded = JsonSerializer.Deserialize<PackRoots>(File.ReadAllText(StorePath));
                if (loaded != null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.TrailersDir)) loaded.TrailersDir = DefaultTrailersDir;
                    if (string.IsNullOrWhiteSpace(loaded.SportDir)) loaded.SportDir = DefaultSportDir;
                    return loaded;
                }
            }
        }
        catch { }
        return new PackRoots();
    }

    public static void Save(PackRoots roots)
    {
        Directory.CreateDirectory(FirstRunBootstrap.DocsRoot);
        var tmp = StorePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(roots, new JsonSerializerOptions { WriteIndented = true }));
        File.Copy(tmp, StorePath, overwrite: true);
        try { File.Delete(tmp); } catch { }
    }
}
