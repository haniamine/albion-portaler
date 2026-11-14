using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

// Turns the route card's settings into the query string of GET /api/route (without
// "from"). Same parameters as routeParams in apps/web/lib/route.ts.
public static class RouteQuery
{
    public const string None = "";
    public const string Safe = "safe";
    public const string Blue = "blue";
    public const string Yellow = "yellow";
    public const string Red = "red";
    public const string Black = "black";
    public const string Road = "road";
    public const string Name = "name";

    // Map kinds of the web app that count as a safe zone, in the order shown.
    public static readonly string[] SafeKinds = { "blue", "yellow", "rest", "smuggler", "city" };
    public static readonly string[] BlackQualities = { "1", "2", "3", "4", "5", "6" };
    public static readonly string[] RoadQualities = { "royal", "low", "medium", "high", "deep", "hideout" };
    public static readonly int[] PartySizes = { 2, 7, 20 };

    // "All within N jumps" lists up to this many maps.
    public const int ReachLimit = 200;
    public const int MaxHops = 15;

    // Null when there is nothing to look for (no objective, or a name too short to search).
    public static string? Build(RouteSettings settings)
    {
        var parts = new List<string>();
        void Add(string key, string value) => parts.Add($"{key}={Uri.EscapeDataString(value)}");

        switch (settings.Objective)
        {
            case Safe:
                var kinds = SafeKinds.Where(settings.SafeKinds.Contains).ToList();
                if (kinds.Count == 0)
                {
                    return null;
                }

                Add("kinds", string.Join(",", kinds));
                break;
            case Blue or Yellow or Red:
                Add("kinds", settings.Objective);
                break;
            case Black or Road:
                Add("kinds", settings.Objective);
                if (settings.Tier is { } tier)
                {
                    Add("tierMin", tier.ToString());
                    if (!settings.TierOrHigher)
                    {
                        Add("tierMax", tier.ToString());
                    }
                }

                var qualities = settings.Objective == Black ? BlackQualities : RoadQualities;
                var index = Array.IndexOf(qualities, settings.Quality);
                if (index >= 0)
                {
                    // Black zones only: Q4 or higher also finds Q5 and Q6.
                    var wanted = settings.Objective == Black && settings.QualityOrHigher ? qualities[index..] : new[] { qualities[index] };
                    Add("qualities", string.Join(",", wanted));
                }

                break;
            case Name:
                var name = settings.Name.Trim();
                if (MapSearch.Terms(name) is null)
                {
                    return null;
                }

                Add("name", name);
                break;
            default:
                return null;
        }

        if (settings.Prefer == "safest")
        {
            Add("prefer", "safest");
        }

        if (settings.PartySize is 7 or 20)
        {
            Add("party", settings.PartySize.ToString());
        }

        if (settings.Reach)
        {
            Add("maxHops", Math.Clamp(settings.MaxHops, 1, MaxHops).ToString());
            Add("limit", ReachLimit.ToString());
        }

        return string.Join("&", parts);
    }
}
