using AlbionPortaler.Client.Services;
using Xunit;

namespace AlbionPortaler.Client.Tests;

public sealed class MapSearchTests
{
    private static readonly string[] Names =
    {
        "Cetitos-Avixnum", "Hasitos-Avaolum", "Avaolum-Cetitos", "Cases-Ugumlos", "Martlock", "Qiient-Et-Tertum"
    };

    private static List<string>? Search(string query) => MapSearch.Search(Names, name => name, query);

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ce")]
    [InlineData("c a")]
    public void WaitsForThreeLetters(string query)
    {
        Assert.Null(Search(query));
    }

    [Fact]
    public void EveryWordMustMatchInAnyOrder()
    {
        Assert.Equal(new[] { "Cetitos-Avixnum", "Avaolum-Cetitos" }, Search("ce av"));
        Assert.Equal(new[] { "Avaolum-Cetitos", "Cetitos-Avixnum" }, Search("av ce"));
        Assert.Equal(new[] { "Cetitos-Avixnum" }, Search("cetitos avix"));
        Assert.Empty(Search("cetitos ugum")!);
    }

    [Fact]
    public void WordsAreCaseInsensitiveRegexes()
    {
        Assert.Equal(new[] { "Martlock" }, Search("^MAR"));
        Assert.Equal(new[] { "Hasitos-Avaolum" }, Search("lum$"));
        Assert.Equal(new[] { "Martlock", "Qiient-Et-Tertum" }, Search("^(mar|qii)"));
    }

    [Fact]
    public void InvalidRegexIsPlainText()
    {
        Assert.Empty(Search("ce(")!);
        Assert.Equal(new[] { "Ce(titos" }, MapSearch.Search(new[] { "Cetitos-Avixnum", "Ce(titos" }, n => n, "ce("));
    }

    [Fact]
    public void HighlightsEveryMatchedWord()
    {
        var terms = MapSearch.Terms("has ava")!;
        Assert.Equal(
            new[] { ("Has", true), ("itos-", false), ("Ava", true), ("olum", false) },
            MapSearch.HighlightParts("Hasitos-Avaolum", terms));
    }
}
