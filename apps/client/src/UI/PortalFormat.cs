using System.Text.RegularExpressions;
using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.UI;

// Same formatting rules as apps/web/lib/format.ts.
public static class PortalFormat
{
    public static readonly TimeSpan ClosingSoon = TimeSpan.FromHours(1);

    public static TimeSpan TimeLeft(PortalConnection connection, DateTime nowUtc)
    {
        // Exits never close.
        return connection.ExpiresAt is { } expiresAt ? expiresAt.ToUniversalTime() - nowUtc : TimeSpan.MaxValue;
    }

    public static string Duration(TimeSpan timeLeft)
    {
        if (timeLeft <= TimeSpan.Zero)
        {
            return "closed";
        }

        var hours = (int)timeLeft.TotalHours;
        return hours > 0 ? $"{hours}h {timeLeft.Minutes:00}m" : $"{timeLeft.Minutes}m";
    }

    // Estimated expiries are an upper bound (first sighting + 24h), shown as "≤ 21h".
    public static string TimeLeftLabel(PortalConnection connection, DateTime nowUtc)
    {
        if (connection.ExpiresAt is null)
        {
            return "exit";
        }

        var timeLeft = TimeLeft(connection, nowUtc);
        if (connection.ExpiresKnown || timeLeft <= TimeSpan.Zero)
        {
            return Duration(timeLeft);
        }

        return $"≤ {(int)Math.Ceiling(timeLeft.TotalHours)}h";
    }

    public static string SizeLabel(int? size)
    {
        return size?.ToString() ?? "?";
    }

    // "6/7" once free slots were read from the in-game tooltip, else the size.
    public static string SlotsLabel(PortalConnection connection)
    {
        return connection.SlotsLeft is { } left ? $"{left}/{SizeLabel(connection.Size)}" : SizeLabel(connection.Size);
    }

    // Accepts what players read when hovering a portal: "3:12", "3h12", "3h 12m", "45m", "192".
    public static int? ParseTimeLeft(string? input)
    {
        var text = Regex.Replace((input ?? "").ToLowerInvariant(), @"\s+", "");
        int total;

        if (Regex.Match(text, @"^(\d{1,2}):(\d{2})$") is { Success: true } clock)
        {
            total = int.Parse(clock.Groups[1].Value) * 60 + int.Parse(clock.Groups[2].Value);
        }
        else if (Regex.Match(text, @"^(\d{1,2})h(?:(\d{1,2})m?)?$") is { Success: true } hours)
        {
            total = int.Parse(hours.Groups[1].Value) * 60 + (hours.Groups[2].Success ? int.Parse(hours.Groups[2].Value) : 0);
        }
        else if (Regex.Match(text, @"^(\d{1,4})m?$") is { Success: true } minutes)
        {
            total = int.Parse(minutes.Groups[1].Value);
        }
        else
        {
            return null;
        }

        return total is >= 1 and <= 24 * 60 ? total : null;
    }
}
