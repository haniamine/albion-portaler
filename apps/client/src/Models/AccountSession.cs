namespace AlbionPortaler.Client.Models;

// Response of POST /api/auth/client.
public sealed class AccountSession
{
    public string Token { get; init; } = "";
    public DateTime ExpiresAt { get; init; }
    public string Username { get; init; } = "";
}
