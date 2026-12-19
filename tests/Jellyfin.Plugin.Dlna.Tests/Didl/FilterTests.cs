using Jellyfin.Plugin.Dlna.Didl;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Didl;

/// <summary>
/// Tests for Filter, which handles the Filter argument of a ContentDirectory Browse or Search
/// request. The renderer lists the DIDL-Lite fields it wants, such as dc:title or res@duration, and
/// the plugin leaves optional fields that aren't listed out of its reply. * means every field.
/// </summary>
public class FilterTests
{
    // * asks for every field, whatever its name.
    [Theory]
    [InlineData("dc:title")]
    [InlineData("res@duration")]
    [InlineData("anything")]
    public void Star_ContainsEverything(string field)
    {
        Assert.True(new Filter("*").Contains(field));
    }

    // A Filter made with no argument also means every field.
    [Fact]
    public void Default_ContainsEverything()
    {
        Assert.True(new Filter().Contains("upnp:albumArtURI"));
    }

    // With a list, only the listed fields are included, and matching ignores case. Listing res does
    // not bring in res@duration: each attribute has to be named.
    [Theory]
    [InlineData("dc:title", true)]
    [InlineData("res", true)]
    [InlineData("DC:TITLE", true)]
    [InlineData("upnp:artist", false)]
    [InlineData("res@duration", false)]
    public void List_ContainsOnlyListedFields(string field, bool expected)
    {
        Assert.Equal(expected, new Filter("dc:title,res").Contains(field));
    }

    // An empty filter asks for no optional fields.
    [Fact]
    public void Empty_ContainsNothing()
    {
        Assert.False(new Filter(string.Empty).Contains("dc:title"));
    }
}
