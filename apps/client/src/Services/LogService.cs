using AlbionPortaler.Client.Models;
using Serilog;
using Serilog.Core;

namespace AlbionPortaler.Client.Services;

public sealed class LogService : IDisposable
{
    private readonly object _syncRoot = new();
    private readonly List<LogEntry> _entries = new();
    private readonly Logger _logger;

    public LogService()
    {
        AppPaths.EnsureDataDirectory();
        _logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(AppPaths.LogPath, rollingInterval: RollingInterval.Day)
            .CreateLogger();
    }

    public event EventHandler<LogEntry>? LogAdded;

    public IReadOnlyList<LogEntry> GetRecentEntries()
    {
        lock (_syncRoot)
        {
            return _entries.ToList();
        }
    }

    public void Information(string message)
    {
        Add("Information", message);
        _logger.Information("{Message}", message);
    }

    public void Warning(string message)
    {
        Add("Warning", message);
        _logger.Warning("{Message}", message);
    }

    public void Error(string message, Exception? exception = null)
    {
        Add("Error", exception is null ? message : $"{message}: {exception.Message}");
        if (exception is null)
        {
            _logger.Error("{Message}", message);
        }
        else
        {
            _logger.Error(exception, "{Message}", message);
        }
    }

    private void Add(string level, string message)
    {
        var entry = new LogEntry
        {
            Level = level,
            Message = message
        };

        lock (_syncRoot)
        {
            _entries.Add(entry);
            if (_entries.Count > 500)
            {
                _entries.RemoveRange(0, _entries.Count - 500);
            }
        }

        LogAdded?.Invoke(this, entry);
    }

    public void Dispose()
    {
        _logger.Dispose();
    }
}
