using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Dlna.Model;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

public class SortCriteriaTests
{
    [Fact]
    public void AscendingTitle()
    {
        var criteria = new SortCriteria("+dc:title");

        Assert.Equal([(ItemSortBy.SortName, SortOrder.Ascending)], criteria.Fields);
        Assert.Equal(SortOrder.Ascending, criteria.SortOrder);
    }

    [Fact]
    public void DescendingDate()
    {
        var criteria = new SortCriteria("-dc:date");

        Assert.Equal([(ItemSortBy.PremiereDate, SortOrder.Descending)], criteria.Fields);
        Assert.Equal(SortOrder.Descending, criteria.SortOrder);
    }

    [Fact]
    public void NoPrefix_IsAscending()
    {
        var criteria = new SortCriteria("dc:title");

        Assert.Equal([(ItemSortBy.SortName, SortOrder.Ascending)], criteria.Fields);
    }

    [Fact]
    public void SeveralFields_KeepRequestedOrder_AndTrackNumberSortsByDiscFirst()
    {
        var criteria = new SortCriteria("+upnp:album,-upnp:originalTrackNumber");

        Assert.Equal(
            [
                (ItemSortBy.Album, SortOrder.Ascending),
                (ItemSortBy.ParentIndexNumber, SortOrder.Descending),
                (ItemSortBy.IndexNumber, SortOrder.Descending)
            ],
            criteria.Fields);
        Assert.Equal(SortOrder.Ascending, criteria.SortOrder);
    }

    [Fact]
    public void SpacesAroundEntries_AreTrimmed()
    {
        var criteria = new SortCriteria(" + dc:title , -dc:date ");

        Assert.Equal(
            [
                (ItemSortBy.SortName, SortOrder.Ascending),
                (ItemSortBy.PremiereDate, SortOrder.Descending)
            ],
            criteria.Fields);
    }

    [Fact]
    public void UnsupportedField_IsSkipped_SupportedOnesKept()
    {
        var criteria = new SortCriteria("+upnp:genre,-dc:title");

        Assert.Equal([(ItemSortBy.SortName, SortOrder.Descending)], criteria.Fields);
        Assert.Equal(SortOrder.Descending, criteria.SortOrder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("+upnp:genre")]
    [InlineData("-")]
    [InlineData(",,")]
    public void NothingUsable_GivesNoFieldsAndAscending(string sort)
    {
        var criteria = new SortCriteria(sort);

        Assert.Empty(criteria.Fields);
        Assert.Equal(SortOrder.Ascending, criteria.SortOrder);
    }

    [Theory]
    [InlineData("Ascending", SortOrder.Ascending)]
    [InlineData("descending", SortOrder.Descending)]
    public void BareSortOrder_IsStillAccepted(string sort, SortOrder expected)
    {
        var criteria = new SortCriteria(sort);

        Assert.Equal(expected, criteria.SortOrder);
        Assert.Empty(criteria.Fields);
    }

    [Fact]
    public void GetSortCapabilities_ListsEverySupportedField()
    {
        var caps = SortCriteria.GetSortCapabilities().Split(',');

        Assert.Equal(
            ["dc:title", "dc:date", "upnp:album", "upnp:artist", "upnp:albumArtist", "upnp:originalTrackNumber", "upnp:episodeNumber", "upnp:rating", "res@duration"],
            caps);
    }

    [Fact]
    public void EveryAdvertisedField_CanBeSortedBy()
    {
        foreach (var field in SortCriteria.GetSortCapabilities().Split(','))
        {
            Assert.NotEmpty(new SortCriteria("+" + field).Fields);
        }
    }
}
