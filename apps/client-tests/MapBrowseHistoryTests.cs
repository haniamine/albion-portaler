using AlbionPortaler.Client.Services;
using Xunit;

namespace AlbionPortaler.Client.Tests;

public sealed class MapBrowseHistoryTests
{
    private const string Live = "TNL-001";

    [Fact]
    public void ClickingMapsBrowsesAndBackForwardWalkTheHistory()
    {
        var history = new MapBrowseHistory();
        Assert.Null(history.BrowseZoneId);
        Assert.False(history.CanGoBack);

        history.Navigate("TNL-002", Live);
        history.Navigate("TNL-003", Live);
        Assert.Equal("TNL-003", history.BrowseZoneId);
        Assert.Equal("TNL-002", history.BrowsedFromZoneId);

        history.Back(Live);
        Assert.Equal("TNL-002", history.BrowseZoneId);
        Assert.Equal("TNL-003", history.BrowsedFromZoneId);
        Assert.True(history.CanGoForward);

        history.Back(Live);
        Assert.Null(history.BrowseZoneId);
        Assert.Equal(Live, history.ViewZoneId(Live));
        Assert.False(history.CanGoBack);

        history.Forward(Live);
        history.Forward(Live);
        Assert.Equal("TNL-003", history.BrowseZoneId);
        Assert.False(history.CanGoForward);
    }

    [Fact]
    public void ClickingAfterGoingBackDropsTheForwardHistory()
    {
        var history = new MapBrowseHistory();
        history.Navigate("TNL-002", Live);
        history.Navigate("TNL-003", Live);
        history.Back(Live);

        history.Navigate("TNL-004", Live);
        Assert.False(history.CanGoForward);
        history.Back(Live);
        Assert.Equal("TNL-002", history.BrowseZoneId);
    }

    [Fact]
    public void ClickingThePlayersMapIsTheLiveView()
    {
        var history = new MapBrowseHistory();
        history.Navigate("TNL-002", Live);
        history.Navigate(Live, Live);

        Assert.Null(history.BrowseZoneId);
        Assert.Equal("TNL-002", history.BrowsedFromZoneId);
        history.Back(Live);
        Assert.Equal("TNL-002", history.BrowseZoneId);
    }

    [Fact]
    public void ChangingMapInGameFollowsThePlayerAndBackReturnsToTheLookedAtMap()
    {
        var history = new MapBrowseHistory();
        history.Navigate("TNL-002", Live);
        history.Navigate("TNL-003", Live);

        history.LiveMoved("TNL-009");
        Assert.Null(history.BrowseZoneId);
        Assert.Null(history.BrowsedFromZoneId);
        Assert.Equal("TNL-009", history.ViewZoneId("TNL-009"));

        history.Back("TNL-009");
        Assert.Equal("TNL-003", history.BrowseZoneId);
    }

    [Fact]
    public void WalkingIntoTheLookedAtMapAddsNoHistory()
    {
        var history = new MapBrowseHistory();
        history.Navigate("TNL-002", Live);
        history.LiveMoved("TNL-002");

        Assert.Null(history.BrowseZoneId);
        history.Back("TNL-002");
        Assert.Equal(Live, history.BrowseZoneId);
        Assert.False(history.CanGoBack);
    }
}
