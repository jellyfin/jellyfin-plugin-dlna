using Jellyfin.Plugin.Dlna.Model;
using MediaBrowser.Model.Dlna;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

/// <summary>
/// Tests for DlnaMaps, which builds two parts of the contentFeatures.dlna.org header the plugin
/// sends with every media file. DLNA.ORG_OP is two digits that tell the renderer how it may seek:
/// the first digit means time seeking (the server can start at a given time) and the second means
/// byte seeking (the renderer can ask for a byte range). DLNA.ORG_FLAGS is a hex bit field that
/// says how the file can be transferred. A wrong value here is a common reason a renderer shows no
/// seek bar or refuses to play.
/// </summary>
public class DlnaMapsTests
{
    // Each row is (known runtime, direct stream, transcode seek setting, expected DLNA.ORG_OP).
    //
    // With no known runtime nothing can be seeked, so the answer is 00. A direct stream is the
    // original file, so the renderer can ask for byte ranges (01). A transcoded stream has no fixed
    // bytes, so only time seeking works (10), unless the device profile says byte seeking works too
    // (11).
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

    // A live stream, such as an internet radio station, has no end. The header must say that
    // seeking is not possible, or a renderer that tries to seek can stall.
    [Fact]
    public void GetOrgOpValue_LiveStreamWithoutRuntime_AllowsNoSeeking()
    {
        Assert.Equal("00", DlnaMaps.GetOrgOpValue(false, true, TranscodeSeekInfo.Auto));
    }

    // Images are always sent whole, so seeking never applies.
    [Fact]
    public void GetImageOrgOpValue_AllowsNoSeeking()
    {
        Assert.Equal("00", DlnaMaps.GetImageOrgOpValue());
    }

    // Each row is a set of flags and the first 8 hex digits we expect for it. 01D00000 is the set
    // the plugin sends for audio and video, and 00D00000 is the set it sends for images.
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
