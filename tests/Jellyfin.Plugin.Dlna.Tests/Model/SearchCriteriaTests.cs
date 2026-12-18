using System;
using Jellyfin.Plugin.Dlna.Model;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

public class SearchCriteriaTests
{
    [Theory]
    [InlineData("upnp:class derivedfrom \"object.item.audioItem\"", SearchType.Audio)]
    [InlineData("upnp:class = \"object.item.audioItem.musicTrack\"", SearchType.Audio)]
    [InlineData("upnp:class derivedfrom \"object.item.videoItem\"", SearchType.Video)]
    [InlineData("upnp:class derivedfrom \"object.item.imageItem\"", SearchType.Image)]
    [InlineData("upnp:class = \"object.item.imageItem.photo\"", SearchType.Image)]
    [InlineData("upnp:class derivedfrom \"object.container.playlistContainer\"", SearchType.Playlist)]
    [InlineData("upnp:class = \"object.container.album.musicAlbum\"", SearchType.MusicAlbum)]
    [InlineData("upnp:class derivedfrom \"object.container.person.musicArtist\"", SearchType.Unknown)]
    [InlineData("UPNP:CLASS DERIVEDFROM \"OBJECT.ITEM.AUDIOITEM\"", SearchType.Audio)]
    [InlineData("(upnp:class derivedfrom \"object.item.audioItem\")", SearchType.Audio)]
    [InlineData("*", SearchType.Unknown)]
    public void SearchType_FromUpnpClass(string search, SearchType expected)
    {
        Assert.Equal(expected, new SearchCriteria(search).SearchType);
    }

    [Fact]
    public void ClassNegated_DoesNotSetSearchType()
    {
        var criteria = new SearchCriteria("upnp:class != \"object.item.audioItem\"");

        Assert.Equal(SearchType.Unknown, criteria.SearchType);
    }

    [Fact]
    public void TitleContains_SetsNameContains()
    {
        var criteria = new SearchCriteria("(upnp:class derivedfrom \"object.item.audioItem\" and dc:title contains \"Blue\")");

        Assert.Equal(SearchType.Audio, criteria.SearchType);
        Assert.Equal("Blue", criteria.NameContains);
        Assert.Null(criteria.SearchTerm);
    }

    [Theory]
    [InlineData("upnp:artist contains \"Miles Davis\"")]
    [InlineData("upnp:album contains \"Miles Davis\"")]
    [InlineData("upnp:albumArtist = \"Miles Davis\"")]
    [InlineData("dc:creator contains \"Miles Davis\"")]
    public void ArtistAlbumOrCreator_SetsSearchTerm(string search)
    {
        var criteria = new SearchCriteria("upnp:class derivedfrom \"object.item.audioItem\" and " + search);

        Assert.Equal("Miles Davis", criteria.SearchTerm);
        Assert.Null(criteria.NameContains);
    }

    [Fact]
    public void QuotedValue_KeepsLogicalWordsAndParentheses()
    {
        var criteria = new SearchCriteria("dc:title contains \"Rock (and Roll) or Not\"");

        Assert.Equal("Rock (and Roll) or Not", criteria.NameContains);
    }

    [Fact]
    public void EscapedQuote_IsUnescaped()
    {
        var criteria = new SearchCriteria("dc:title contains \"Say \\\"Hi\\\"\"");

        Assert.Equal("Say \"Hi\"", criteria.NameContains);
    }

    [Fact]
    public void FirstTitleWins()
    {
        var criteria = new SearchCriteria("dc:title contains \"A\" or dc:title contains \"B\"");

        Assert.Equal("A", criteria.NameContains);
    }

    [Theory]
    [InlineData("dc:title != \"Blue\"")]
    [InlineData("dc:title < \"Blue\"")]
    [InlineData("dc:title doesNotContain \"Blue\"")]
    [InlineData("dc:title contains \"\"")]
    public void UnusableComparison_IsIgnored(string search)
    {
        Assert.Null(new SearchCriteria(search).NameContains);
    }

    [Fact]
    public void TruncatedValue_IsReadToTheEnd()
    {
        var criteria = new SearchCriteria("dc:title contains \"Blu");

        Assert.Equal("Blu", criteria.NameContains);
    }

    [Fact]
    public void UnknownProperty_IsIgnored()
    {
        var criteria = new SearchCriteria("upnp:genre contains \"Jazz\"");

        Assert.Equal(SearchType.Unknown, criteria.SearchType);
        Assert.Null(criteria.NameContains);
        Assert.Null(criteria.SearchTerm);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void EmptyOrNull_Throws(string? search)
    {
        Assert.ThrowsAny<ArgumentException>(() => new SearchCriteria(search!));
    }
}
