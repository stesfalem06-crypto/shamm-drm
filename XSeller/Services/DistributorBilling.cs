namespace XSeller.Services;

public static class DistributorBilling
{
    public sealed record MovieLine(string Title, string VideoId, int Transfers, int Nakfa);
    public sealed record DistributorLine(string Code, string Name, int Total, int Today, int Nakfa, List<MovieLine> Movies);
    public sealed record Report(List<DistributorLine> Distributors, int Total, int Today, int Nakfa);

    public sealed record Sale(string VideoId, string Title, string DistributorCode, int TokenPrice, DateTime SentLocal, string Kind);

    public static Report Summarize(IEnumerable<Sale> sales, DateTime todayLocal)
    {
        var groups = new Dictionary<string, DistributorLine>(StringComparer.OrdinalIgnoreCase);
        var movies = new Dictionary<string, Dictionary<string, MovieLine>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sale in sales)
        {
            if (!string.Equals(sale.Kind, "protected", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(sale.Kind, "pass-use", StringComparison.OrdinalIgnoreCase))
                continue;
            var code = string.IsNullOrWhiteSpace(sale.DistributorCode) ? PackageSeal.UnassignedCode : sale.DistributorCode;
            if (!groups.TryGetValue(code, out var line))
            {
                line = new DistributorLine(code, PackageSeal.Label(code), 0, 0, 0, []);
                groups[code] = line;
                movies[code] = new Dictionary<string, MovieLine>(StringComparer.OrdinalIgnoreCase);
            }
            var today = sale.SentLocal >= todayLocal ? 1 : 0;
            groups[code] = line with { Total = line.Total + 1, Today = line.Today + today, Nakfa = line.Nakfa + sale.TokenPrice };
            var map = movies[code];
            if (map.TryGetValue(sale.VideoId, out var movie))
                map[sale.VideoId] = movie with { Transfers = movie.Transfers + 1, Nakfa = movie.Nakfa + sale.TokenPrice };
            else
                map[sale.VideoId] = new MovieLine(sale.Title, sale.VideoId, 1, sale.TokenPrice);
        }

        var list = new List<DistributorLine>();
        foreach (var d in PackageSeal.Distributors)
        {
            if (groups.TryGetValue(d.Code, out var line))
                list.Add(line with { Movies = movies[d.Code].Values.OrderByDescending(m => m.Transfers).ThenBy(m => m.Title).ToList() });
            else
                list.Add(new DistributorLine(d.Code, d.Name, 0, 0, 0, []));
        }
        if (groups.TryGetValue(PackageSeal.UnassignedCode, out var old))
            list.Add(old with { Name = PackageSeal.UnassignedLabel, Movies = movies[PackageSeal.UnassignedCode].Values.OrderByDescending(m => m.Transfers).ThenBy(m => m.Title).ToList() });

        return new Report(list, list.Sum(x => x.Total), list.Sum(x => x.Today), list.Sum(x => x.Nakfa));
    }
}
