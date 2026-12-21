namespace Watermark.Core;

public static class ShopList
{
    public static IReadOnlyList<string> ParseText(string text)
    {
        var shops = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(text ?? "");
        string? line;
        var first = true;
        int? shopColumn = null;

        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                continue;

            var cells = SplitCsv(trimmed);
            if (first)
            {
                first = false;
                shopColumn = FindShopHeader(cells);
                if (shopColumn is not null)
                    continue;
            }

            var name = shopColumn is int col && col < cells.Count ? cells[col].Trim() : cells[0].Trim();
            if (name.Length == 0)
                continue;
            if (seen.Add(name))
                shops.Add(name);
        }

        return shops;
    }

    public static IReadOnlyList<string> ParseFile(string path) =>
        ParseText(File.ReadAllText(path));

    private static int? FindShopHeader(IReadOnlyList<string> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            var h = cells[i].Trim().Trim('"').ToLowerInvariant();
            if (h is "shop" or "shop name" or "shopname" or "name" or "store")
                return i;
        }
        return null;
    }

    private static List<string> SplitCsv(string line)
    {
        var cells = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
                continue;
            }

            if ((c == ',' || c == ';' || c == '\t') && !quoted)
            {
                cells.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(c);
        }
        cells.Add(current.ToString());
        return cells;
    }
}
