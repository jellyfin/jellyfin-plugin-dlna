using System;
using Jellyfin.Plugin.Dlna.Model;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

/// <summary>
/// Tests for SearchCriteria, which reads the search string a renderer sends with a ContentDirectory
/// Search request, for example: upnp:class derivedfrom "object.item.audioItem" and dc:title
/// contains "Blue". The plugin uses three things from it: the kind of item (SearchType), a title to
/// match (NameContains) and an artist or album name to match (SearchTerm). Everything else in the
/// string is ignored.
/// </summary>
public class SearchCriteriaTests
{
    // The upnp:class value picks the kind of item. Both = and derivedfrom work, case doesn't matter
    // and outer parentheses are allowed. Music artists have no search type of their own, so they
    // give Unknown, as does *, which means search everything.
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

    // != means everything except that class, which the plugin can't express, so the class is
    // ignored.
    [Fact]
    public void ClassNegated_DoesNotSetSearchType()
    {
        var criteria = new SearchCriteria("upnp:class != \"object.item.audioItem\"");

        Assert.Equal(SearchType.Unknown, criteria.SearchType);
    }

    // dc:title contains sets the title filter and leaves the artist and album filter empty.
    [Fact]
    public void TitleContains_SetsNameContains()
    {
        var criteria = new SearchCriteria("(upnp:class derivedfrom \"object.item.audioItem\" and dc:title contains \"Blue\")");

        Assert.Equal(SearchType.Audio, criteria.SearchType);
        Assert.Equal("Blue", criteria.NameContains);
        Assert.Null(criteria.SearchTerm);
    }

    // upnp:artist, upnp:album, upnp:albumArtist and dc:creator all set the same search term, which
    // the plugin matches against artist and album names.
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

    // Words like and and or, and parentheses, inside quotes are part of the value, not part of the
    // search logic.
    [Fact]
    public void QuotedValue_KeepsLogicalWordsAndParentheses()
    {
        var criteria = new SearchCriteria("dc:title contains \"Rock (and Roll) or Not\"");

        Assert.Equal("Rock (and Roll) or Not", criteria.NameContains);
    }

    // A quote mark inside a value is sent with a backslash in front of it and is read back as a
    // plain quote mark.
    [Fact]
    public void EscapedQuote_IsUnescaped()
    {
        var criteria = new SearchCriteria("dc:title contains \"Say \\\"Hi\\\"\"");

        Assert.Equal("Say \"Hi\"", criteria.NameContains);
    }

    // When the string has more than one title test, only the first is used.
    [Fact]
    public void FirstTitleWins()
    {
        var criteria = new SearchCriteria("dc:title contains \"A\" or dc:title contains \"B\"");

        Assert.Equal("A", criteria.NameContains);
    }

    // Comparisons the plugin can't use (not equal, less than, does not contain) and empty values
    // leave the title filter unset, so they never match the wrong items.
    [Theory]
    [InlineData("dc:title != \"Blue\"")]
    [InlineData("dc:title < \"Blue\"")]
    [InlineData("dc:title doesNotContain \"Blue\"")]
    [InlineData("dc:title contains \"\"")]
    public void UnusableComparison_IsIgnored(string search)
    {
        Assert.Null(new SearchCriteria(search).NameContains);
    }

    // A value with no closing quote is read to the end of the string instead of failing.
    [Fact]
    public void TruncatedValue_IsReadToTheEnd()
    {
        var criteria = new SearchCriteria("dc:title contains \"Blu");

        Assert.Equal("Blu", criteria.NameContains);
    }

    // Properties the plugin doesn't search on, such as upnp:genre, are ignored.
    [Fact]
    public void UnknownProperty_IsIgnored()
    {
        var criteria = new SearchCriteria("upnp:genre contains \"Jazz\"");

        Assert.Equal(SearchType.Unknown, criteria.SearchType);
        Assert.Null(criteria.NameContains);
        Assert.Null(criteria.SearchTerm);
    }

    // An empty or missing search string is an error.
    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void EmptyOrNull_Throws(string? search)
    {
        Assert.ThrowsAny<ArgumentException>(() => new SearchCriteria(search!));
    }
}
