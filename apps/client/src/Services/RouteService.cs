using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

// The routes from a map to the player's objective, as last fetched from the web app.
// Loading is true until the first answer; Error is set when the last fetch failed
// (the routes are then the previous ones).
public sealed record RouteResult(IReadOnlyList<MapRoute> Routes, bool Loading, string? Error);

// Routes from the maps the client shows (the player's map, and the one looked at in
// the graph) to the objective in the settings. The web app computes them
// (GET /api/route); they are asked again every few seconds, since portals open and close.
public sealed class RouteService
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RetryAfterError = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(1);

    private readonly SettingsService _settingsService;
    private readonly ApiClient _apiClient;
    private readonly LogService _logService;
    private readonly object _sync = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private string? _query;

    public RouteService(SettingsService settingsService, ApiClient apiClient, LogService logService)
    {
        _settingsService = settingsService;
        _apiClient = apiClient;
        _logService = logService;
        _query = RouteQuery.Build(settingsService.Current.Route);
    }

    // New routes arrived (raised on the thread that asked for them).
    public event EventHandler? Changed;

    public bool HasObjective
    {
        get
        {
            lock (_sync)
            {
                return _query is not null;
            }
        }
    }

    // The objective or its options changed: every route is asked again.
    public void Invalidate()
    {
        lock (_sync)
        {
            _query = RouteQuery.Build(_settingsService.Current.Route);
            _entries.Clear();
        }
    }

    // Null without an objective. Stale routes are returned while fresh ones load.
    public RouteResult? Get(string fromZoneId)
    {
        string query;
        Entry entry;
        lock (_sync)
        {
            if (_query is null)
            {
                return null;
            }

            query = _query;
            var now = DateTime.UtcNow;
            if (!_entries.TryGetValue(fromZoneId, out entry!))
            {
                entry = new Entry();
                _entries[fromZoneId] = entry;
            }

            entry.AskedAt = now;
            var wait = entry.Error is null ? MaxAge : RetryAfterError;
            if (entry.Fetching || now - entry.FetchedAt < wait)
            {
                return entry.Result;
            }

            entry.Fetching = true;
        }

        _ = FetchAsync(fromZoneId, query, entry);
        return entry.Result;
    }

    private async Task FetchAsync(string fromZoneId, string query, Entry entry)
    {
        IReadOnlyList<MapRoute>? routes = null;
        string? error = null;
        try
        {
            routes = (await _apiClient.GetRoutesAsync(_settingsService.Current, fromZoneId, query)).Routes;
        }
        catch (ApiClientException exception)
        {
            error = exception.Message;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            _logService.Error("Could not load the route", exception);
        }

        lock (_sync)
        {
            entry.Fetching = false;
            entry.FetchedAt = DateTime.UtcNow;
            entry.Loaded = true;
            entry.Error = error;
            entry.Routes = routes ?? entry.Routes;

            // Maps nobody looks at any more.
            var cutoff = DateTime.UtcNow - ForgetAfter;
            foreach (var stale in _entries.Where(pair => pair.Value.AskedAt < cutoff).Select(pair => pair.Key).ToList())
            {
                _entries.Remove(stale);
            }

            // The objective changed while this was loading: these routes are not shown.
            if (query != _query)
            {
                return;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Entry
    {
        public IReadOnlyList<MapRoute> Routes { get; set; } = Array.Empty<MapRoute>();
        public bool Loaded { get; set; }
        public bool Fetching { get; set; }
        public string? Error { get; set; }
        public DateTime FetchedAt { get; set; } = DateTime.MinValue;
        public DateTime AskedAt { get; set; }

        public RouteResult Result => new(Routes, Loading: !Loaded, Error);
    }
}
