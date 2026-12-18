using Jellyfin.Plugin.Dlna.Model;
using MediaBrowser.Model.Dlna;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

public class DlnaMapsTests
{
    [Theory]
    [InlineData(false, true, TranscodeSeekInfo.Auto, "00")]
    [InlineData(false, false, TranscodeSeekInfo.Bytes, "00")]
    [InlineData(true, true, TranscodeSeekInfo.Auto, "01")]
    [InlineData(true, true, TranscodeSeekInfo.Bytes, "01")]
    [InlineData(true, false, TranscodeSeekInfo.Auto, "10")]
    [InlineData(true, false, TranscodeSeekInfo.Bytes, "11")]
    public void GetOrgOpValue_ReturnsSeekBits(bool hasKnownRuntime, bool isDirectStream, TranscodeSeekInfo seekInfo, string expected)
    {
        Assert.Equal(expected, DlnaMaps.GetOrgOpValue(hasKnownRuntime, isDirectStream, seekInfo));
    }

    [Fact]
    public void GetOrgOpValue_LiveStreamWithoutRuntime_AllowsNoSeeking()
    {
        // Internet radio and other live streams have no known runtime
        Assert.Equal("00", DlnaMaps.GetOrgOpValue(false, true, TranscodeSeekInfo.Auto));
    }

    [Fact]
    public void GetImageOrgOpValue_AllowsNoSeeking()
    {
        Assert.Equal("00", DlnaMaps.GetImageOrgOpValue());
    }

    [Theory]
    [InlineData(DlnaFlags.DlnaV15, "00100000")]
    [InlineData(DlnaFlags.StreamingTransferMode | DlnaFlags.BackgroundTransferMode | DlnaFlags.InteractiveTransferMode | DlnaFlags.DlnaV15, "01D00000")]
    [InlineData(DlnaFlags.BackgroundTransferMode | DlnaFlags.InteractiveTransferMode | DlnaFlags.DlnaV15, "00D00000")]
    [InlineData(DlnaFlags.SenderPaced, "80000000")]
    [InlineData(DlnaFlags.TimeBasedSeek | DlnaFlags.ByteBasedSeek, "60000000")]
    public void FlagsToString_FormatsPrimaryFlagsAndReservedZeros(DlnaFlags flags, string expectedPrefix)
    {
        var result = DlnaMaps.FlagsToString(flags);

        // DLNA.ORG_FLAGS is 8 hex digits of primary flags followed by 24 reserved zero digits
        Assert.Equal(32, result.Length);
        Assert.Equal(expectedPrefix + new string('0', 24), result);
    }
}
