using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

// Talks to the Albion Portaler web app (apps/web/app/api).
public sealed class ApiClient : IDisposable
{
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    // Raised on any thread when the web app refuses a request made with the account token
    // (it expired, or the player signed out from the website).
    public event EventHandler? AccountRejected;

    // Signs the client in to the player's account: the token goes in ClientSettings.AccountToken.
    public Task<AccountSession> SignInAsync(ClientSettings settings, string username, string password, CancellationToken cancellationToken = default)
    {
        return SendAsync<AccountSession>(settings, HttpMethod.Post, "api/auth/client", new { username, password }, cancellationToken);
    }

    // Forgets the account token on the web app.
    public async Task SignOutAsync(ClientSettings settings, CancellationToken cancellationToken = default)
    {
        await SendAsync<JsonElement>(settings, HttpMethod.Delete, "api/auth/client", body: null, cancellationToken);
    }

    // The account the token belongs to; null when it expired or was revoked.
    public async Task<string?> GetAccountUsernameAsync(ClientSettings settings, CancellationToken cancellationToken = default)
    {
        var response = await SendAsync<AccountResponse>(settings, HttpMethod.Get, "api/auth/me", body: null, cancellationToken);
        return response.User?.Username;
    }

    public Task<AccountProfile> GetProfileAsync(ClientSettings settings, CancellationToken cancellationToken = default)
    {
        return SendAsync<AccountProfile>(settings, HttpMethod.Get, "api/profile", body: null, cancellationToken);
    }

    public async Task<bool> CheckHealthAsync(ClientSettings settings, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(BuildUri(settings, "api/health"), cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task<ConnectionsResponse> GetConnectionsAsync(
        ClientSettings settings,
        string zoneId,
        CancellationToken cancellationToken = default)
    {
        var path = $"api/connections?zone={Uri.EscapeDataString(zoneId)}";
        return await SendAsync<ConnectionsResponse>(settings, HttpMethod.Get, path, body: null, cancellationToken);
    }

    // Every open Roads portal and "????", without the static exits (they are in the game data).
    public async Task<ConnectionsResponse> GetPortalsAsync(ClientSettings settings, CancellationToken cancellationToken = default)
    {
        return await SendAsync<ConnectionsResponse>(settings, HttpMethod.Get, "api/connections?kind=portal", body: null, cancellationToken);
    }

    // Routes from a map to the nearest maps that match `query` (see RouteQuery.Build).
    public async Task<RouteResponse> GetRoutesAsync(
        ClientSettings settings,
        string fromZoneId,
        string query,
        CancellationToken cancellationToken = default)
    {
        var path = $"api/route?from={Uri.EscapeDataString(fromZoneId)}&{query}";
        return await SendAsync<RouteResponse>(settings, HttpMethod.Get, path, body: null, cancellationToken);
    }

    // Every map with its contents and the players' corrections (used by the map search).
    public async Task<IReadOnlyList<MapContents>> GetMapsAsync(ClientSettings settings, CancellationToken cancellationToken = default)
    {
        var response = await SendAsync<MapsEnvelope>(settings, HttpMethod.Get, "api/maps", body: null, cancellationToken);
        return response.Maps;
    }

    public Task<MapChangeResponse> ReportMapChangeAsync(
        ClientSettings settings,
        MapChangeReport report,
        CancellationToken cancellationToken = default)
    {
        return SendAsync<MapChangeResponse>(settings, HttpMethod.Post, "api/client/map-change", report, cancellationToken);
    }

    public Task<PortalScanResponse> ReportPortalsAsync(
        ClientSettings settings,
        PortalScanReport report,
        CancellationToken cancellationToken = default)
    {
        return SendAsync<PortalScanResponse>(settings, HttpMethod.Post, "api/client/portals", report, cancellationToken);
    }

    public Task<MinimapScanResponse> ReportMinimapScanAsync(
        ClientSettings settings,
        MinimapScanReport report,
        CancellationToken cancellationToken = default)
    {
        return SendAsync<MinimapScanResponse>(settings, HttpMethod.Post, "api/client/minimap-scan", report, cancellationToken);
    }

    // Only the given fields change; pass clearSize to mark the size as unknown again.
    public async Task<PortalConnection> UpdateConnectionAsync(
        ClientSettings settings,
        string connectionId,
        int? size,
        bool clearSize,
        int? timeLeftMinutes,
        CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object?>();
        if (size.HasValue || clearSize)
        {
            body["size"] = size;
        }

        if (timeLeftMinutes.HasValue)
        {
            body["timeLeftMinutes"] = timeLeftMinutes.Value;
        }

        var response = await SendAsync<ConnectionEnvelope>(
            settings,
            HttpMethod.Patch,
            $"api/connections/{Uri.EscapeDataString(connectionId)}",
            body,
            cancellationToken);
        return response.Connection ?? throw new ApiClientException("The web app returned an empty portal.", null);
    }

    public async Task DeleteConnectionAsync(
        ClientSettings settings,
        string connectionId,
        CancellationToken cancellationToken = default)
    {
        await SendAsync<JsonElement>(
            settings,
            HttpMethod.Delete,
            $"api/connections/{Uri.EscapeDataString(connectionId)}",
            body: null,
            cancellationToken);
    }

    private async Task<T> SendAsync<T>(
        ClientSettings settings,
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, BuildUri(settings, path));
        // A signed-in player's token also opens a site locked with an access key.
        var bearer = !string.IsNullOrWhiteSpace(settings.AccountToken) ? settings.AccountToken : settings.AccessKey;
        if (!string.IsNullOrWhiteSpace(bearer))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, JsonDefaults.Options);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new ApiClientException($"Web app unreachable: {exception.Message}", null);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                    && !string.IsNullOrWhiteSpace(settings.AccountToken)
                    && !path.StartsWith("api/auth/", StringComparison.Ordinal))
                {
                    AccountRejected?.Invoke(this, EventArgs.Empty);
                }

                throw new ApiClientException($"Web app returned HTTP {(int)response.StatusCode}: {ReadError(text)}", (int)response.StatusCode);
            }

            return JsonSerializer.Deserialize<T>(text, JsonDefaults.Options)
                ?? throw new ApiClientException("The web app returned an empty response.", (int)response.StatusCode);
        }
    }

    private static string ReadError(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                return error.GetString() ?? text;
            }
        }
        catch (JsonException)
        {
            // Not JSON; fall through to the raw text.
        }

        return text.Length <= 200 ? text : text[..200];
    }

    private static Uri BuildUri(ClientSettings settings, string relativePath)
    {
        var normalizedBase = settings.ApiBaseUrl.Trim().TrimEnd('/') + "/";
        return new Uri(new Uri(normalizedBase), relativePath);
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    private sealed class AccountResponse
    {
        public AccountUser? User { get; init; }
    }

    private sealed class AccountUser
    {
        public string Username { get; init; } = "";
    }

    private sealed class MapsEnvelope
    {
        public List<MapContents> Maps { get; init; } = new();
    }

    private sealed class ConnectionEnvelope
    {
        public PortalConnection? Connection { get; init; }
    }
}

public sealed class ApiClientException : Exception
{
    public ApiClientException(string message, int? statusCode)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }

    // 4xx other than 401 will fail the same way on every retry.
    public bool IsPermanent => StatusCode is >= 400 and < 500 and not 401 and not 408 and not 429;
}
