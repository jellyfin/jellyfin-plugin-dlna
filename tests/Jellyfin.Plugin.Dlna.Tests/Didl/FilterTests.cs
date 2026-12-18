using Jellyfin.Plugin.Dlna.Didl;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Didl;

public class FilterTests
{
    [Theory]
    [InlineData("dc:title")]
    [InlineData("res@duration")]
    [InlineData("anything")]
    public void Star_ContainsEverything(string field)
    {
        Assert.True(new Filter("*").Contains(field));
    }

    [Fact]
    public void Default_ContainsEverything()
    {
        Assert.True(new Filter().Contains("upnp:albumArtURI"));
    }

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

    [Fact]
    public void Empty_ContainsNothing()
    {
        Assert.False(new Filter(string.Empty).Contains("dc:title"));
    }
}
