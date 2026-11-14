using System.Text.RegularExpressions;

namespace AlbionPortaler.Client.Services.Tooltips;

// A line found by the OCR, with its box in the recognized image.
public sealed record OcrLine(string Text, double Left, double Top, double Width, double Height);

// Turns the OCR text of a Roads portal tooltip into values:
//   Road of Avalon to
//   Casos-Ayosrom
//   [6/7 ▮▮▮▮▮▮▯]                  [+ 04:45]
//   Free to use 5 m 47 s     Closes in 9 h 50 m
public static class PortalTooltipParser
{
    private static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(24) + TimeSpan.FromMinutes(10);

    private static readonly Regex Duration = new(
        @"(?<!\d)(?:(?<hours>\d{1,2})\s*h(?:\s*(?<minutes>\d{1,2})\s*m)?|(?<minutes>\d{1,2})\s*m(?:\s*(?<seconds>\d{1,2})\s*s)?)(?![a-z])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // OCR confusions in timers: "lh 24m" for "1h 24m" (the duration regex then saw only
    // "24m", an hour short), "2O m" for "20 m". A number right before h, m or s may hold
    // l, I, |, ! for 1 and O, o for 0; they are replaced one for one, so positions hold.
    private static readonly Regex DigitLikeNumber = new(@"(?<![A-Za-z])[lI|!Oo0-9]+(?=\s*[hms](?![a-z]))", RegexOptions.Compiled);

    // Portals hold 2, 7 or 20 players. The OCR often reads the slash as 1, l or I ("617").
    private static readonly Regex SlotsWithSlash = new(@"(?<!\d)(\d{1,2})\s*/\s*(20|7|2)(?!\d)", RegexOptions.Compiled);
    private static readonly Regex SlotsMisread = new(@"(?<!\d)(\d{1,2})[1lI|\\](20|7|2)(?!\d)", RegexOptions.Compiled);

    // The zone the portal leads to: the only Roads-connected zone named in the text.
    public static string? FindDestination(IEnumerable<OcrLine> lines, ZoneCatalog zones, string currentZoneId)
    {
        var votes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var words = line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var matches = new HashSet<string>(StringComparer.Ordinal);
            for (var start = 0; start < words.Length; start++)
            {
                for (var count = 1; count <= 3 && start + count <= words.Length; count++)
                {
                    if (zones.MatchPortalZoneName(string.Join(' ', words, start, count)) is { } zoneId &&
                        zones.IsRoadConnection(currentZoneId, zoneId))
                    {
                        matches.Add(zoneId);
                    }
                }
            }

            foreach (var zoneId in matches)
            {
                votes[zoneId] = votes.GetValueOrDefault(zoneId) + 1;
            }
        }

        var ranked = votes.OrderByDescending(pair => pair.Value).ToList();
        return ranked.Count == 1 || (ranked.Count > 1 && ranked[0].Value > ranked[1].Value) ? ranked[0].Key : null;
    }

    // "Closes in" is the duration right of that label; without the label, the rightmost
    // duration (the personal "Free to use" timer sits left of it).
    public static TimeSpan? FindClosesIn(IReadOnlyList<OcrLine> durationLines, IEnumerable<OcrLine> labelLines)
    {
        var label = labelLines.Concat(durationLines)
            .FirstOrDefault(line => line.Text.Contains("Closes", StringComparison.OrdinalIgnoreCase));
        var labelLeft = label is null
            ? double.NegativeInfinity
            : label.Left + label.Width * label.Text.IndexOf("Closes", StringComparison.OrdinalIgnoreCase) / Math.Max(1, label.Text.Length);

        var candidates = new List<(double Left, TimeSpan Value)>();
        foreach (var line in durationLines)
        {
            foreach (Match match in Duration.Matches(FixDigits(line.Text)))
            {
                var value = new TimeSpan(
                    match.Groups["hours"].Success ? int.Parse(match.Groups["hours"].Value) : 0,
                    match.Groups["minutes"].Success ? int.Parse(match.Groups["minutes"].Value) : 0,
                    match.Groups["seconds"].Success ? int.Parse(match.Groups["seconds"].Value) : 0);
                var left = line.Left + line.Width * match.Index / Math.Max(1, line.Text.Length);
                if (value > TimeSpan.Zero && value <= MaxLifetime && left >= labelLeft - line.Height)
                {
                    candidates.Add((left, value));
                }
            }
        }

        return candidates.Count == 0 ? null : candidates.MaxBy(candidate => candidate.Left).Value;
    }

    public static string FixDigits(string text)
    {
        return DigitLikeNumber.Replace(text, match => string.Concat(match.Value.Select(character => character switch
        {
            'l' or 'I' or '|' or '!' => '1',
            'O' or 'o' => '0',
            _ => character
        })));
    }

    // "6/7" → (6, 7): free slots and portal size.
    public static (int SlotsLeft, int Size)? ParseSlots(string text)
    {
        foreach (var pattern in new[] { SlotsWithSlash, SlotsMisread })
        {
            foreach (Match match in pattern.Matches(text))
            {
                var left = int.Parse(match.Groups[1].Value);
                var size = int.Parse(match.Groups[2].Value);
                if (left <= size)
                {
                    return (left, size);
                }
            }
        }

        return null;
    }
}
