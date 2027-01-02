using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using XSeller.Models;

namespace XSeller.Services;

/// <summary>
/// Instant Everything-style matcher. Default haystack is the item's own name
/// (plus protected title). Parent folders match only when Match Path is on.
/// </summary>
public static class SearchEngine
{
    public static bool IsMatch(LibraryItem item, string? query, SearchOptions? options = null)
    {
        var q = SearchQuery.Parse(query, options ?? SearchOptions.Default);
        return q.IsEmpty || q.Matches(item);
    }

    public static string Haystack(LibraryItem item, SearchOptions options)
    {
        if (options.MatchPath)
        {
            var path = item.FilePath ?? "";
            if (item.IsEncrypted && !string.IsNullOrWhiteSpace(item.Title) &&
                path.IndexOf(item.Title, StringComparison.OrdinalIgnoreCase) < 0)
                return path + " " + item.Title;
            return path;
        }

        if (!string.IsNullOrEmpty(item.SearchBlob) && !options.MatchCase && !options.MatchDiacritics && !options.EnableRegex && !options.MatchPath)
            return item.SearchBlob;

        var name = item.Name ?? "";
        if (item.IsEncrypted && !string.IsNullOrWhiteSpace(item.Title) &&
            !string.Equals(item.Title, name, StringComparison.OrdinalIgnoreCase))
            return name + " " + item.Title;
        return name;
    }
}

public sealed class SearchQuery
{
    private readonly SearchOptions _opt;
    private readonly string[] _tokens;
    private readonly Regex? _regex;
    private readonly bool _invalidRegex;

    public bool IsEmpty { get; }

    private SearchQuery(SearchOptions opt, string[] tokens, Regex? regex, bool invalidRegex, bool empty)
    {
        _opt = opt;
        _tokens = tokens;
        _regex = regex;
        _invalidRegex = invalidRegex;
        IsEmpty = empty;
    }

    public static SearchQuery Parse(string? query, SearchOptions options)
    {
        var raw = query ?? "";
        if (string.IsNullOrWhiteSpace(raw))
            return new SearchQuery(options, [], null, false, true);

        if (options.EnableRegex)
        {
            try
            {
                var flags = RegexOptions.CultureInvariant | RegexOptions.Compiled;
                if (!options.MatchCase) flags |= RegexOptions.IgnoreCase;
                var pattern = options.MatchDiacritics ? raw : FoldDiacritics(raw);
                return new SearchQuery(options, [], new Regex(pattern, flags), false, false);
            }
            catch (ArgumentException)
            {
                return new SearchQuery(options, [], null, true, false);
            }
        }

        var tokens = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (!options.MatchCase) token = token.ToLowerInvariant();
            if (!options.MatchDiacritics) token = FoldDiacritics(token);
            tokens[i] = token;
        }
        return new SearchQuery(options, tokens, null, false, tokens.Length == 0);
    }

    public bool Matches(LibraryItem item)
    {
        if (IsEmpty) return true;
        if (_invalidRegex) return false;

        var hay = SearchEngine.Haystack(item, _opt);
        var prepared = !_opt.MatchPath && !_opt.MatchCase && !_opt.MatchDiacritics && !_opt.EnableRegex
                       && !string.IsNullOrEmpty(item.SearchBlob);
        if (!prepared)
        {
            if (!_opt.MatchCase) hay = hay.ToLowerInvariant();
            if (!_opt.MatchDiacritics) hay = FoldDiacritics(hay);
        }

        if (_regex != null) return _regex.IsMatch(hay);

        foreach (var token in _tokens)
        {
            if (!TokenMatches(hay, token)) return false;
        }
        return true;
    }

    private bool TokenMatches(string hay, string token)
    {
        if (token.IndexOfAny(['*', '?']) >= 0)
            return WildcardMatch(hay, token, _opt.MatchWholeWord);

        if (_opt.MatchWholeWord)
            return ContainsWholeWord(hay, token);

        return hay.IndexOf(token, StringComparison.Ordinal) >= 0;
    }

    internal static bool ContainsWholeWord(string hay, string token)
    {
        if (token.Length == 0) return true;
        var start = 0;
        while (start <= hay.Length - token.Length)
        {
            var i = hay.IndexOf(token, start, StringComparison.Ordinal);
            if (i < 0) return false;
            var before = i == 0 || !IsWordChar(hay[i - 1]);
            var afterIdx = i + token.Length;
            var after = afterIdx >= hay.Length || !IsWordChar(hay[afterIdx]);
            if (before && after) return true;
            start = i + 1;
        }
        return false;
    }

    internal static bool WildcardMatch(string hay, string pattern, bool wholeWord)
    {
        if (!wholeWord)
        {
            // Everything: *.mp4 matches names that fit the pattern; bare * is all.
            if (WildcardFit(hay, pattern)) return true;
            // Also allow the pattern to match a substring when it is not anchored by * at both ends?
            // voidtools: * is "any characters", so *.mp4 is a full-name pattern.
            return false;
        }

        foreach (var word in SplitWords(hay))
            if (WildcardFit(word, pattern)) return true;
        return WildcardFit(hay, pattern);
    }

    internal static bool WildcardFit(string text, string pattern)
    {
        var t = 0;
        var p = 0;
        var starT = -1;
        var starP = -1;
        while (t < text.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == text[t]))
            {
                t++; p++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                starP = p++;
                starT = t;
            }
            else if (starP >= 0)
            {
                p = starP + 1;
                t = ++starT;
            }
            else return false;
        }
        while (p < pattern.Length && pattern[p] == '*') p++;
        return p == pattern.Length;
    }

    private static IEnumerable<string> SplitWords(string hay)
    {
        var start = -1;
        for (var i = 0; i <= hay.Length; i++)
        {
            var word = i < hay.Length && IsWordChar(hay[i]);
            if (word && start < 0) start = i;
            if (!word && start >= 0)
            {
                yield return hay[start..i];
                start = -1;
            }
        }
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    internal static string FoldDiacritics(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        var formD = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var c in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
