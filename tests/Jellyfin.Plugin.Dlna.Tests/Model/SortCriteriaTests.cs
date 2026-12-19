using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Dlna.Model;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

/// <summary>
/// Tests for SortCriteria, which reads the sort string a renderer sends with a Browse or Search
/// request, for example: +upnp:album,-dc:title. Each entry is a DIDL-Lite field with + for
/// ascending or - for descending. The plugin turns each supported field into a Jellyfin sort field
/// (Fields). SortOrder is the order of the first supported entry.
/// </summary>
public class SortCriteriaTests
{
    // +dc:title sorts by Jellyfin's sort name, A to Z.
    [Fact]
    public void AscendingTitle()
    {
        var criteria = new SortCriteria("+dc:title");

        Assert.Equal([(ItemSortBy.SortName, SortOrder.Ascending)], criteria.Fields);
        Assert.Equal(SortOrder.Ascending, criteria.SortOrder);
    }

    // -dc:date sorts by premiere date, newest first.
    [Fact]
    public void DescendingDate()
    {
        var criteria = new SortCriteria("-dc:date");

        Assert.Equal([(ItemSortBy.PremiereDate, SortOrder.Descending)], criteria.Fields);
        Assert.Equal(SortOrder.Descending, criteria.SortOrder);
    }

    // An entry with no + or - is ascending.
    [Fact]
    public void NoPrefix_IsAscending()
    {
        var criteria = new SortCriteria("dc:title");

        Assert.Equal([(ItemSortBy.SortName, SortOrder.Ascending)], criteria.Fields);
    }

    // Entries keep the order the renderer asked for. Track number maps to two Jellyfin fields, disc
    // number then track number, so tracks on a multi-disc album stay in order.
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

    // Spaces around entries and after the + or - are ignored.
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

    // A field the plugin can't sort on is skipped, and the rest still apply. SortOrder then comes
    // from the first entry that was kept.
    [Fact]
    public void UnsupportedField_IsSkipped_SupportedOnesKept()
    {
        var criteria = new SortCriteria("+upnp:genre,-dc:title");

        Assert.Equal([(ItemSortBy.SortName, SortOrder.Descending)], criteria.Fields);
        Assert.Equal(SortOrder.Descending, criteria.SortOrder);
    }

    // When nothing in the string can be used, there are no sort fields and the order is ascending.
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

    // A string that is only the word Ascending or Descending, in any case, sets the order with no
    // fields.
    [Theory]
    [InlineData("Ascending", SortOrder.Ascending)]
    [InlineData("descending", SortOrder.Descending)]
    public void BareSortOrder_IsStillAccepted(string sort, SortOrder expected)
    {
        var criteria = new SortCriteria(sort);

        Assert.Equal(expected, criteria.SortOrder);
        Assert.Empty(criteria.Fields);
    }

    // This is the list the plugin advertises through GetSortCapabilities. Renderers use it to
    // decide which sort options they can ask for, so a change here is visible to them.
    [Fact]
    public void GetSortCapabilities_ListsEverySupportedField()
    {
        var caps = SortCriteria.GetSortCapabilities().Split(',');

        Assert.Equal(
            ["dc:title", "dc:date", "upnp:album", "upnp:artist", "upnp:albumArtist", "upnp:originalTrackNumber", "upnp:episodeNumber", "upnp:rating", "res@duration"],
            caps);
    }

    // Every field the plugin advertises must also work when a renderer sorts by it. This catches a
    // field added to one list but not the other.
    [Fact]
    public void EveryAdvertisedField_CanBeSortedBy()
    {
        foreach (var field in SortCriteria.GetSortCapabilities().Split(','))
        {
            Assert.NotEmpty(new SortCriteria("+" + field).Fields);
        }
    }
}
