using System.Text.RegularExpressions;

namespace AlbionPortaler.Client.Services;

// Map name search. Same rules as apps/web/lib/map-search.ts.
//
// Each word of the query is a case-insensitive regex. A map matches when its name
// matches every word, in any order and not necessarily side by side: "ce av" finds
// "Cetitos-Avixnum". A word that is not a valid regex is matched as plain text.
public static class MapSearch
{
    // The search starts once the query has this many characters (spaces not counted).
    public const int MinQueryLetters = 3;

    // A typed pattern must never freeze the window.
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(50);
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Null while the query is too short to search.
    public static IReadOnlyList<Regex>? Terms(string? query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Sum(word => word.Length) < MinQueryLetters ? null : words.Select(WordRegex).ToList();
    }

    public static bool MatchesAll(string name, IReadOnlyList<Regex> terms)
    {
        return terms.All(term => MatchIndex(term, name) >= 0);
    }

    // Names that start with the first word come first, then by name.
    public static List<T>? Search<T>(IEnumerable<T> items, Func<T, string> name, string? query)
    {
        var terms = Terms(query);
        if (terms is null)
        {
            return null;
        }

        return items
            .Where(item => MatchesAll(name(item), terms))
            .OrderBy(item => MatchIndex(terms[0], name(item)))
            .ThenBy(name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // The name cut into plain and matched parts, for highlighting.
    public static IReadOnlyList<(string Text, bool Hit)> HighlightParts(string name, IReadOnlyList<Regex> terms)
    {
        var hits = new bool[name.Length];
        foreach (var term in terms)
        {
            try
            {
                foreach (Match match in term.Matches(name))
                {
                    Array.Fill(hits, true, match.Index, match.Length);
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // Leave the name unmarked.
            }
        }

        var parts = new List<(string Text, bool Hit)>();
        var start = 0;
        for (var index = 1; index <= name.Length; index++)
        {
            if (index == name.Length || hits[index] != hits[start])
            {
                parts.Add((name[start..index], hits[start]));
                start = index;
            }
        }

        return parts;
    }

    private static Regex WordRegex(string word)
    {
        try
        {
            return new Regex(word, Options, MatchTimeout);
        }
        catch (ArgumentException)
        {
            return new Regex(Regex.Escape(word), Options, MatchTimeout);
        }
    }

    // Where the first match of a word starts, or -1.
    private static int MatchIndex(Regex term, string name)
    {
        try
        {
            var match = term.Match(name);
            return match.Success ? match.Index : -1;
        }
        catch (RegexMatchTimeoutException)
        {
            return -1;
        }
    }
}
