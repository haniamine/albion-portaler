using System.Text.Json;
using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

public sealed class SettingsService
{
    private readonly LogService _logService;

    public SettingsService(LogService logService)
    {
        _logService = logService;
    }

    public ClientSettings Current { get; private set; } = new();

    public event EventHandler<ClientSettings>? SettingsChanged;

    public async Task<ClientSettings> LoadAsync()
    {
        AppPaths.EnsureDataDirectory();

        if (!File.Exists(AppPaths.SettingsPath))
        {
            await SaveAsync(Current);
            _logService.Information($"Created settings file at {AppPaths.SettingsPath}");
            return Current;
        }

        try
        {
            var json = await File.ReadAllTextAsync(AppPaths.SettingsPath);
            Current = JsonSerializer.Deserialize<ClientSettings>(json, JsonDefaults.Options) ?? new ClientSettings();
            Normalize(Current);
            _logService.Information("Loaded settings.");
        }
        catch (Exception exception)
        {
            _logService.Error("Failed to load settings; using defaults", exception);
            Current = new ClientSettings();
        }

        return Current;
    }

    public async Task SaveAsync(ClientSettings settings)
    {
        AppPaths.EnsureDataDirectory();
        Normalize(settings);

        var json = JsonSerializer.Serialize(settings, JsonDefaults.PrettyOptions);
        await File.WriteAllTextAsync(AppPaths.SettingsPath, json);
        Current = settings;
        _logService.Information("Saved settings.");
        SettingsChanged?.Invoke(this, settings);
    }

    private static void Normalize(ClientSettings settings)
    {
        settings.ApiBaseUrl = string.IsNullOrWhiteSpace(settings.ApiBaseUrl)
            ? "http://localhost:3100"
            : settings.ApiBaseUrl.Trim().TrimEnd('/');
        settings.AccessKey = settings.AccessKey.Trim();
        settings.AccountToken = (settings.AccountToken ?? "").Trim();
        settings.AccountUsername = settings.AccountToken.Length > 0 ? (settings.AccountUsername ?? "").Trim() : "";

        var overlay = settings.Overlay ??= new OverlaySettings();
        overlay.Hotkey = GlobalHotkey.TryParse(overlay.Hotkey, out _, out _) ? overlay.Hotkey : new OverlaySettings().Hotkey;
        overlay.Opacity = Math.Clamp(overlay.Opacity, 0.2, 1);
        overlay.BackgroundOpacity = Math.Clamp(overlay.BackgroundOpacity, 0, 1);
        overlay.Width = Math.Clamp(overlay.Width, OverlaySettings.MinSize, 2000);
        overlay.Height = Math.Clamp(overlay.Height, OverlaySettings.MinSize, 2000);
        overlay.Hidden = (overlay.Hidden ?? new List<string>()).Distinct().ToList();

        var route = settings.Route ??= new RouteSettings();
        route.Objective ??= "";
        route.SafeKinds = (route.SafeKinds ?? new List<string>()).Distinct().ToList();
        route.Name ??= "";
        route.MaxHops = Math.Clamp(route.MaxHops, 1, RouteQuery.MaxHops);
        route.Prefer = route.Prefer == "safest" ? "safest" : "shortest";
        route.PartySize = RouteQuery.PartySizes.Contains(route.PartySize) ? route.PartySize : 2;
    }
}
