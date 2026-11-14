using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using Xunit;

namespace AlbionPortaler.Client.Tests;

// The query strings must be the ones readRouteParams (apps/web/lib/route.ts) reads.
public sealed class RouteQueryTests
{
    [Fact]
    public void NoObjectiveOrAnIncompleteOneAsksForNothing()
    {
        Assert.Null(RouteQuery.Build(new RouteSettings()));
        Assert.Null(RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Safe, SafeKinds = new() }));
        Assert.Null(RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Name, Name = " qi " }));
        Assert.Null(RouteQuery.Build(new RouteSettings { Objective = "treasure" }));
    }

    [Fact]
    public void SafeZoneListsTheTickedKindsInAFixedOrder()
    {
        Assert.Equal(
            "kinds=blue%2Cyellow%2Crest%2Csmuggler%2Ccity",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Safe }));
        Assert.Equal(
            "kinds=rest%2Csmuggler",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Safe, SafeKinds = new() { "smuggler", "rest", "castle" } }));
    }

    [Theory]
    [InlineData(RouteQuery.Blue, "kinds=blue")]
    [InlineData(RouteQuery.Yellow, "kinds=yellow")]
    [InlineData(RouteQuery.Red, "kinds=red")]
    public void ZoneColorsIgnoreTierAndQuality(string objective, string expected)
    {
        Assert.Equal(expected, RouteQuery.Build(new RouteSettings { Objective = objective, Tier = 8, Quality = "5" }));
    }

    [Fact]
    public void BlackZonesTakeATierAndAQualityOrHigher()
    {
        Assert.Equal("kinds=black", RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Black }));
        Assert.Equal(
            "kinds=black&tierMin=7&qualities=4%2C5%2C6",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Black, Tier = 7, Quality = "4" }));
        Assert.Equal(
            "kinds=black&tierMin=8&tierMax=8&qualities=5",
            RouteQuery.Build(new RouteSettings
            {
                Objective = RouteQuery.Black, Tier = 8, TierOrHigher = false, Quality = "5", QualityOrHigher = false
            }));
        // A road's quality left over from another objective is not a black zone's.
        Assert.Equal("kinds=black", RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Black, Quality = "deep" }));
    }

    [Fact]
    public void RoadsTakeATierAndOneQuality()
    {
        Assert.Equal(
            "kinds=road&tierMin=8",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Road, Tier = 8 }));
        Assert.Equal(
            "kinds=road&qualities=high",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Road, Quality = "high" }));
    }

    [Fact]
    public void NamesOptionsAndReachAreSent()
    {
        Assert.Equal(
            "name=qii%20at&prefer=safest&party=7",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Name, Name = " qii at ", Prefer = "safest", PartySize = 7 }));
        Assert.Equal(
            "kinds=red&maxHops=5&limit=200",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Red, Reach = true, MaxHops = 5 }));
        Assert.Equal(
            "kinds=red&maxHops=15&limit=200",
            RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Red, Reach = true, MaxHops = 99 }));
    }
}
