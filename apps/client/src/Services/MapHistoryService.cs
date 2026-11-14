using System.Text.Json;
using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

// Keeps recent map visits on this PC, including visits from capture replays.
public sealed class MapHistoryService
{
    private const int MaxEntries = 1000;
    private readonly object _sync = new();
    private readonly List<MapChange> _entries = new();
    private readonly LogService _log;

    public MapHistoryService(MapTracker tracker, LogService log)
    {
        _log = log;
        try
        {
            if (File.Exists(AppPaths.MapHistoryPath))
            {
                _entries.AddRange((JsonSerializer.Deserialize<List<MapChange>>(
                    File.ReadAllText(AppPaths.MapHistoryPath), JsonDefaults.Options) ?? new()).TakeLast(MaxEntries));
            }
        }
        catch (Exception exception)
        {
            _log.Error("Could not load map history", exception);
        }

        tracker.MapChanged += (_, change) => Add(change);
    }

    public IReadOnlyList<MapChange> Recent()
    {
        lock (_sync)
        {
            return _entries.AsEnumerable().Reverse().ToList();
        }
    }

    private void Add(MapChange change)
    {
        lock (_sync)
        {
            _entries.Add(change);
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }

            try
            {
                File.WriteAllText(AppPaths.MapHistoryPath, JsonSerializer.Serialize(_entries, JsonDefaults.Options));
            }
            catch (Exception exception)
            {
                _log.Error("Could not save map history", exception);
            }
        }
    }
}
