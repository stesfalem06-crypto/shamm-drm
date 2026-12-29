using System.Text.Json;

namespace XSportOrganizer.Core;

public sealed class AppSettings
{
    public string OutputRoot { get; set; } = "";
    public string Mode { get; set; } = "Copy";
    public string LastSportFolder { get; set; } = "";

    public OrganizeMode OrganizeMode =>
        Mode.Equals("Move", StringComparison.OrdinalIgnoreCase) ? OrganizeMode.Move : OrganizeMode.Copy;
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DefaultPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "XSportOrganizer",
            "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings, string? path = null)
    {
        path ??= DefaultPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
