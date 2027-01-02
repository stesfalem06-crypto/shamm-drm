namespace XSeller.Services;

/// <summary>
/// Everything-style search toggles. Match Path is off by default so a query
/// matches the item's own file or folder name, never an ancestor directory.
/// </summary>
public sealed class SearchOptions
{
    public bool MatchCase { get; set; }
    public bool MatchWholeWord { get; set; }
    public bool MatchPath { get; set; }
    public bool MatchDiacritics { get; set; }
    public bool EnableRegex { get; set; }

    public static SearchOptions Default { get; } = new();

    public SearchOptions Clone() => new()
    {
        MatchCase = MatchCase,
        MatchWholeWord = MatchWholeWord,
        MatchPath = MatchPath,
        MatchDiacritics = MatchDiacritics,
        EnableRegex = EnableRegex,
    };

    public string StatusFlags(string? filter)
    {
        var parts = new List<string>();
        if (MatchCase) parts.Add("CASE");
        if (MatchWholeWord) parts.Add("WHOLE WORD");
        if (MatchPath) parts.Add("PATH");
        if (MatchDiacritics) parts.Add("DIACRITICS");
        if (EnableRegex) parts.Add("REGEX");
        if (!string.IsNullOrWhiteSpace(filter) &&
            !string.Equals(filter, "Everything", StringComparison.OrdinalIgnoreCase))
            parts.Add(filter.ToUpperInvariant());
        return string.Join("  ", parts);
    }
}
