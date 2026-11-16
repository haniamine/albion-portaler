using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

// The player's account on the web app. The client is usable only signed in: every report
// carries the account token, so the scans show on the player's profile and count for the
// leaderboard. The web app refuses scans without an account.
public sealed class AccountService : IDisposable
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(30);

    private readonly SettingsService _settingsService;
    private readonly ApiClient _apiClient;
    private readonly LogService _logService;
    private readonly CancellationTokenSource _cancellation = new();
    private int _checking;

    public AccountService(SettingsService settingsService, ApiClient apiClient, LogService logService)
    {
        _settingsService = settingsService;
        _apiClient = apiClient;
        _logService = logService;
        // A refused report: check the token at once rather than at the next 30-minute check.
        _apiClient.AccountRejected += (_, _) => _ = Task.Run(CheckAsync);
    }

    // Raised on any thread when the player signs in or out, or the session expires.
    public event EventHandler? Changed;

    public string? Username => _settingsService.Current.AccountToken.Length > 0 ? _settingsService.Current.AccountUsername : null;

    // True after the web app forgot the token (expired, or signed out from the website).
    public bool SessionExpired { get; private set; }

    // Checks the token now and every 30 minutes.
    public void Start()
    {
        _ = Task.Run(async () =>
        {
            while (!_cancellation.IsCancellationRequested)
            {
                await CheckAsync();
                try
                {
                    await Task.Delay(CheckInterval, _cancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        });
    }

    // Throws ApiClientException with the web app's message (e.g. a wrong password).
    public async Task SignInAsync(string apiBaseUrl, string username, string password)
    {
        var settings = _settingsService.Current;
        var session = await _apiClient.SignInAsync(
            new ClientSettings { ApiBaseUrl = apiBaseUrl, AccessKey = settings.AccessKey },
            username,
            password);

        settings.ApiBaseUrl = apiBaseUrl;
        settings.AccountToken = session.Token;
        settings.AccountUsername = session.Username;
        await _settingsService.SaveAsync(settings);
        SessionExpired = false;
        _logService.Information($"Signed in as {session.Username}.");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task SignOutAsync()
    {
        var settings = _settingsService.Current;
        try
        {
            await _apiClient.SignOutAsync(settings);
        }
        catch (ApiClientException exception)
        {
            // The token is forgotten here anyway; it expires on its own on the web app.
            _logService.Warning($"Could not sign out on the web app: {exception.Message}");
        }

        await ClearAsync(expired: false);
        _logService.Information("Signed out.");
    }

    // Throws ApiClientException when offline or signed out.
    public Task<AccountProfile> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        return _apiClient.GetProfileAsync(_settingsService.Current, cancellationToken);
    }

    private async Task CheckAsync()
    {
        // One check at a time: a burst of refused reports triggers a single check.
        if (Username is null || Interlocked.Exchange(ref _checking, 1) == 1)
        {
            return;
        }

        try
        {
            if (await _apiClient.GetAccountUsernameAsync(_settingsService.Current, _cancellation.Token) is null)
            {
                _logService.Warning("The account session expired; sign in again in Settings.");
                await ClearAsync(expired: true);
            }
        }
        catch (Exception exception) when (exception is ApiClientException or OperationCanceledException)
        {
            // Offline or shutting down: check again later.
        }
        finally
        {
            Volatile.Write(ref _checking, 0);
        }
    }

    private async Task ClearAsync(bool expired)
    {
        var settings = _settingsService.Current;
        settings.AccountToken = "";
        settings.AccountUsername = "";
        await _settingsService.SaveAsync(settings);
        SessionExpired = expired;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _cancellation.Cancel();
    }
}
