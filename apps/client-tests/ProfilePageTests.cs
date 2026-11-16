using AlbionPortaler.Client.UI;
using Xunit;

namespace AlbionPortaler.Client.Tests;

// The client's avatar and times must match the web app's (Avatar.tsx, account-rules.ts, format.ts).
public sealed class ProfilePageTests
{
    [Theory]
    [InlineData("Kaiizer", "KA")]
    [InlineData("dark_knight", "DK")]
    [InlineData("x", "X")]
    public void InitialsMatchTheWebApp(string username, string expected)
    {
        Assert.Equal(expected, ProfilePage.Initials(username));
    }

    [Theory]
    [InlineData("amiine", 147)]
    [InlineData("Kaiizer", 1)]
    [InlineData("dark_knight", 198)]
    public void AvatarHueMatchesTheWebApp(string username, int expected)
    {
        Assert.Equal(expected, ProfilePage.Hue(username));
    }

    [Fact]
    public void TimesAgoMatchTheWebApp()
    {
        var now = new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("just now", ProfilePage.FormatAgo(now.AddSeconds(-30), now));
        Assert.Equal("5m ago", ProfilePage.FormatAgo(now.AddMinutes(-5), now));
        Assert.Equal("47h ago", ProfilePage.FormatAgo(now.AddHours(-47), now));
        Assert.Equal("3d ago", ProfilePage.FormatAgo(now.AddDays(-3), now));
    }
}
