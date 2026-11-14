using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

public sealed class ZoneCatalog
{
    private static readonly Regex RoadIdPattern = new(@"^TNL-\d+$", RegexOptions.Compiled);
    private static readonly HashSet<string> PortalColors = new(StringComparer.Ordinal)
    {
        "road", "road-hideout", "black", "red", "yellow", "blue"
    };
    private static readonly HashSet<string> OpenWorldColors = new(StringComparer.Ordinal)
    {
        "black", "red", "yellow", "blue"
    };

    private readonly Dictionary<string, ZoneInfo> _zones;
    private readonly Dictionary<string, string> _portalZoneIdsByName;
    private readonly Dictionary<string, string> _portalZoneIdsByLetters;

    private ZoneCatalog(Dictionary<string, ZoneInfo> zones)
    {
        _zones = zones;

        // Portal zone names are unique (duplicates are only city halls and dens).
        _portalZoneIdsByName = zones.Values
            .Where(zone => PortalColors.Contains(zone.Color))
            .GroupBy(zone => zone.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.OrdinalIgnoreCase);
        _portalZoneIdsByLetters = _portalZoneIdsByName
            .GroupBy(pair => LettersOnly(pair.Key))
            .Where(group => group.Key.Length > 0 && group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Value, StringComparer.Ordinal);
    }

    public int Count => _zones.Count;

    public IEnumerable<ZoneInfo> All => _zones.Values;

    public static ZoneCatalog Load(LogService logService)
    {
        try
        {
            var catalog = FromJson(File.ReadAllText(AppPaths.ZonesPath));
            logService.Information($"Loaded {catalog.Count} zones.");
            return catalog;
        }
        catch (Exception exception)
        {
            logService.Error($"Could not load zone data from {AppPaths.ZonesPath}; zone names will show as ids", exception);
            return new ZoneCatalog(new Dictionary<string, ZoneInfo>());
        }
    }

    public static ZoneCatalog FromJson(string json)
    {
        var zones = JsonSerializer.Deserialize<List<ZoneInfo>>(json, JsonDefaults.Options) ?? new List<ZoneInfo>();
        return new ZoneCatalog(zones.ToDictionary(zone => zone.Id, StringComparer.Ordinal));
    }

    public ZoneInfo? Find(string? zoneId)
    {
        return zoneId is not null && _zones.TryGetValue(zoneId, out var zone) ? zone : null;
    }

    // Instances look like "@HIDEOUT@TNL-168@<guid>": show them as "Hideout · Qiient-Et-Tertum".
    public string DisplayName(string zoneId)
    {
        if (Find(zoneId) is { } zone)
        {
            return zone.Name;
        }

        var parts = zoneId.Split('@', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (zoneId.StartsWith('@') && parts.Length >= 2)
        {
            var kind = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(parts[0].ToLowerInvariant().Replace('_', ' '));
            return $"{kind} · {Find(parts[1])?.Name ?? parts[1]}";
        }

        return zoneId;
    }

    // Maps a zone id ("TNL-245") or a zone name ("Cieites-Ugumlos") to a portal zone id.
    public string? ResolvePortalZoneId(string text)
    {
        if (IsPortalZone(text))
        {
            return text;
        }

        return _portalZoneIdsByName.TryGetValue(text, out var zoneId) ? zoneId : null;
    }

    // Maps a zone name read by OCR ("casos_Ayosrom") to a portal zone id. Only letters
    // count, and up to one wrong letter per six is accepted when a single zone is that close.
    public string? MatchPortalZoneName(string text)
    {
        var letters = LettersOnly(text);
        if (letters.Length < 4)
        {
            return null;
        }

        if (_portalZoneIdsByLetters.TryGetValue(letters, out var exact))
        {
            return exact;
        }

        var allowed = letters.Length / 6;
        string? best = null;
        var bestDistance = int.MaxValue;
        var tie = false;
        foreach (var (name, zoneId) in _portalZoneIdsByLetters)
        {
            if (Math.Abs(name.Length - letters.Length) > allowed)
            {
                continue;
            }

            var distance = EditDistance(name, letters, allowed);
            if (distance < bestDistance)
            {
                (best, bestDistance, tie) = (zoneId, distance, false);
            }
            else if (distance == bestDistance)
            {
                tie = true;
            }
        }

        return bestDistance <= allowed && !tie ? best : null;
    }

    private static string LettersOnly(string text)
    {
        return new string(text.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());
    }

    // Levenshtein distance, giving up (returning limit + 1) once it exceeds the limit.
    private static int EditDistance(string first, string second, int limit)
    {
        var previous = Enumerable.Range(0, second.Length + 1).ToArray();
        var current = new int[second.Length + 1];
        for (var i = 1; i <= first.Length; i++)
        {
            current[0] = i;
            var rowMinimum = i;
            for (var j = 1; j <= second.Length; j++)
            {
                var substitution = previous[j - 1] + (first[i - 1] == second[j - 1] ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
                rowMinimum = Math.Min(rowMinimum, current[j]);
            }

            if (rowMinimum > limit)
            {
                return limit + 1;
            }

            (previous, current) = (current, previous);
        }

        return previous[second.Length];
    }

    public bool IsRoadZone(string zoneId)
    {
        return Find(zoneId) is { } zone ? zone.Color.StartsWith("road", StringComparison.Ordinal) : RoadIdPattern.IsMatch(zoneId);
    }

    public bool IsPortalZone(string zoneId)
    {
        return Find(zoneId) is { } zone ? PortalColors.Contains(zone.Color) : RoadIdPattern.IsMatch(zoneId);
    }

    // Same rule as apps/web/lib/zones.ts: only portals that touch the Avalonian Roads.
    public bool IsRoadConnection(string fromZoneId, string toZoneId)
    {
        return !string.Equals(fromZoneId, toZoneId, StringComparison.Ordinal) &&
            IsPortalZone(fromZoneId) &&
            IsPortalZone(toZoneId) &&
            (IsRoadZone(fromZoneId) || IsRoadZone(toZoneId));
    }

    // A walk between open-world zones, or into a city gate, through an exit listed in
    // the world data. Same rule as isStaticExit in apps/web/lib/zones.ts.
    public bool IsStaticExit(string fromZoneId, string toZoneId)
    {
        if (Find(fromZoneId) is not { } from || Find(toZoneId) is not { } to || from.Id == to.Id)
        {
            return false;
        }

        var fromOpen = OpenWorldColors.Contains(from.Color);
        var toOpen = OpenWorldColors.Contains(to.Color);
        return (fromOpen || toOpen) &&
            (fromOpen || from.Color == "city") &&
            (toOpen || to.Color == "city") &&
            (from.Exits.Contains(to.Id) || to.Exits.Contains(from.Id));
    }
}
