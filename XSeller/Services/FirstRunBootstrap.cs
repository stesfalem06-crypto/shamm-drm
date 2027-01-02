using System.Diagnostics;
using System.IO;

namespace XSeller.Services;

/// <summary>
/// Zero-config first launch: create folders, ensure ADB server is up,
/// write defaults. Shop owner only installs/runs the exe — no manual setup.
/// </summary>
public static class FirstRunBootstrap
{
    public static string DocsRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "XSeller");

    public static string LibraryDir => Path.Combine(DocsRoot, "Library");
    public static string PlainDir => Path.Combine(DocsRoot, "Plain");
    public static string TrailersDir => Path.Combine(DocsRoot, "Trailers");
    public static string SportDir => Path.Combine(DocsRoot, "Sport");
    public static string MarkerPath => Path.Combine(DocsRoot, ".ready");

    public static void Run()
    {
        Directory.CreateDirectory(LibraryDir);
        Directory.CreateDirectory(PlainDir);
        Directory.CreateDirectory(TrailersDir);
        Directory.CreateDirectory(SportDir);
        Directory.CreateDirectory(DocsRoot);

        // Shop name default once
        var shopPath = Path.Combine(DocsRoot, "shopname.txt");
        if (!File.Exists(shopPath))
            File.WriteAllText(shopPath, Environment.MachineName);

        // Drop a short "put files here" note only once (not a setup wizard)
        var readmeLib = Path.Combine(LibraryDir, "PUT_PROTECTED_PACKAGES_HERE.txt");
        if (!File.Exists(readmeLib))
            File.WriteAllText(readmeLib,
                "Copy .shammvid + .shammmeta packages from Xama Master into this folder.\n" +
                "X Seller indexes them automatically.\n");

        var readmePlain = Path.Combine(PlainDir, "PUT_OPEN_MEDIA_HERE.txt");
        if (!File.Exists(readmePlain))
            File.WriteAllText(readmePlain,
                "Optional: put open (non-encrypted) media here for fast search + send.\n" +
                "Supported: video, PDF, images, and .exe. Downloads / Videos / Desktop are\n" +
                "also indexed by default (customize via Add / Remove media folder).\n");

        var readmeTrailers = Path.Combine(TrailersDir, "PUT_TRAILERS_HERE.txt");
        if (!File.Exists(readmeTrailers))
            File.WriteAllText(readmeTrailers,
                "Put offline trailer videos in this folder.\n" +
                "In X Seller, click Tools › Sync Trailers & Sport Pack (or the Dashboard button)\n" +
                "to copy them to the phone. They are never copied automatically on USB plug-in.\n");

        var readmeSport = Path.Combine(SportDir, "PUT_SPORT_PACK_HERE.txt");
        if (!File.Exists(readmeSport))
            File.WriteAllText(readmeSport,
                "Put sport-pack.json plus highlight / reel videos in this folder.\n" +
                "Highlights go in highlights\\ and reels in reels\\.\n" +
                "In X Seller, click Tools › Sync Trailers & Sport Pack to copy them to the phone.\n" +
                "They are never copied automatically on USB plug-in.\n");

        Directory.CreateDirectory(Path.Combine(SportDir, "highlights"));
        Directory.CreateDirectory(Path.Combine(SportDir, "reels"));
        var sportJson = Path.Combine(SportDir, "sport-pack.json");
        if (!File.Exists(sportJson))
            File.WriteAllText(sportJson,
                "{\n  \"format\": \"xama-sport\",\n  \"version\": 1,\n  \"league\": \"Premier League\",\n  \"fixtures\": [],\n  \"highlights\": [],\n  \"reels\": [],\n  \"news\": [],\n  \"stats\": [],\n  \"table\": [],\n  \"predictions\": []\n}\n");

        // The adb server is started by AdbService's watcher thread (without redirected
        // pipes, which would hang on the forked daemon). Nothing to do here, so launch
        // is never delayed by adb.

        File.WriteAllText(MarkerPath, DateTime.UtcNow.ToString("O"));
    }

    public static string? ResolveAdb() => AdbService.ResolveAdb();
}
