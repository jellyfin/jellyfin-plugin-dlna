using Jellyfin.Plugin.Dlna.Model;
using MediaBrowser.Model.Dlna;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

/// <summary>
/// Tests for ContentFeatureBuilder, which builds the whole contentFeatures.dlna.org header value
/// for a file. The value joins four parts with semicolons: DLNA.ORG_PN (the profile name),
/// DLNA.ORG_OP (how seeking works), DLNA.ORG_CI (0 for the original file, 1 when the server
/// converted it) and DLNA.ORG_FLAGS. These tests compare the full string, because renderers are
/// strict about it. BuildAudioHeader takes: device profile, container, codec, bitrate, sample rate,
/// channels, bit depth, whether it's a direct stream, runtime and the transcode seek setting.
/// BuildImageHeader takes: device profile, container, width, height, whether it's a direct stream
/// and an optional profile name.
/// </summary>
public class ContentFeatureBuilderTests
{
    // Runtimes are in .NET ticks of 100 nanoseconds, so this is one hour
    private const long OneHour = 36_000_000_000;

    // Streaming, background and interactive transfer modes plus DLNA 1.5
    private const string AudioFlags = "DLNA.ORG_FLAGS=01D00000000000000000000000000000";

    // Background and interactive transfer modes plus DLNA 1.5
    private const string ImageFlags = "DLNA.ORG_FLAGS=00D00000000000000000000000000000";

    // An mp3 file sent as is, with a known length. The renderer may seek by bytes (OP=01) and the
    // file is the original (CI=0).
    [Fact]
    public void BuildAudioHeader_DirectMp3_HasProfileByteSeekAndNativeConversion()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 320_000, 44_100, 2, 16, true, OneHour, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_PN=MP3;DLNA.ORG_OP=01;DLNA.ORG_CI=0;" + AudioFlags, header);
    }

    // A live stream, such as an internet radio station, has no runtime, so the header must say no
    // seeking (OP=00).
    [Fact]
    public void BuildAudioHeader_LiveStreamWithoutRuntime_AllowsNoSeeking()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 128_000, 44_100, 2, null, true, null, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_PN=MP3;DLNA.ORG_OP=00;DLNA.ORG_CI=0;" + AudioFlags, header);
    }

    // When the server transcodes, the renderer can seek by time but not by bytes (OP=10), and CI=1
    // says the file was converted.
    [Fact]
    public void BuildAudioHeader_Transcoded_HasTimeSeekAndTranscodedConversion()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 320_000, 44_100, 2, null, false, OneHour, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_PN=MP3;DLNA.ORG_OP=10;DLNA.ORG_CI=1;" + AudioFlags, header);
    }

    // Some device profiles say a transcoded stream also supports byte seeking. Then both seek modes
    // are on (OP=11).
    [Fact]
    public void BuildAudioHeader_TranscodedWithByteSeekProfile_HasBothSeekModes()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 320_000, 44_100, 2, null, false, OneHour, TranscodeSeekInfo.Bytes);

        Assert.Contains(";DLNA.ORG_OP=11;", header, System.StringComparison.Ordinal);
    }

    // With no codec given, the profile name still comes from the container. AAC at 256 kbps is
    // under the 320 kbps limit, so it gets AAC_ISO_320.
    [Theory]
    [InlineData("flac", "FLAC")]
    [InlineData("aac", "AAC_ISO_320")]
    [InlineData("ogg", "OGG")]
    public void BuildAudioHeader_KnownContainer_UsesResolvedProfileName(string container, string expectedPn)
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), container, null, 256_000, 44_100, 2, null, true, OneHour, TranscodeSeekInfo.Auto);

        Assert.StartsWith("DLNA.ORG_PN=" + expectedPn + ";", header, System.StringComparison.Ordinal);
    }

    // Opus has no DLNA profile, so the header leaves out DLNA.ORG_PN and starts with DLNA.ORG_OP.
    [Fact]
    public void BuildAudioHeader_UnknownContainer_OmitsProfileName()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "opus", "opus", 128_000, 48_000, 2, null, true, OneHour, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_OP=01;DLNA.ORG_CI=0;" + AudioFlags, header);
    }

    // A device profile can set its own profile name for a container, for renderers that expect a
    // non-standard name. That name wins over the one the resolver picks.
    [Fact]
    public void BuildAudioHeader_DeviceResponseProfile_OverridesResolvedProfileName()
    {
        var profile = new DlnaDeviceProfile
        {
            ResponseProfiles =
            [
                new ResponseProfile { Type = DlnaProfileType.Audio, Container = "mp3", OrgPn = "MP3X" }
            ]
        };

        var header = ContentFeatureBuilder.BuildAudioHeader(
            profile, "mp3", "mp3", 320_000, 44_100, 2, null, true, OneHour, TranscodeSeekInfo.Auto);

        Assert.StartsWith("DLNA.ORG_PN=MP3X;", header, System.StringComparison.Ordinal);
    }

    // A response profile only applies to the container it names, so an mp3 file ignores one written
    // for flac.
    [Fact]
    public void BuildAudioHeader_ResponseProfileForOtherContainer_IsIgnored()
    {
        var profile = new DlnaDeviceProfile
        {
            ResponseProfiles =
            [
                new ResponseProfile { Type = DlnaProfileType.Audio, Container = "flac", OrgPn = "CUSTOM" }
            ]
        };

        var header = ContentFeatureBuilder.BuildAudioHeader(
            profile, "mp3", "mp3", 320_000, 44_100, 2, null, true, OneHour, TranscodeSeekInfo.Auto);

        Assert.StartsWith("DLNA.ORG_PN=MP3;", header, System.StringComparison.Ordinal);
    }

    // A 160x120 JPEG is a thumbnail (JPEG_TN). Images never allow seeking, and they use the image
    // flag set.
    [Fact]
    public void BuildImageHeader_SmallJpeg_HasThumbnailProfileAndNoSeeking()
    {
        var header = ContentFeatureBuilder.BuildImageHeader(new DlnaDeviceProfile(), "jpg", 160, 120, true);

        Assert.Equal("DLNA.ORG_PN=JPEG_TN;DLNA.ORG_OP=00;DLNA.ORG_CI=0;" + ImageFlags, header);
    }

    // When the caller already knows the profile name, it passes it in and the builder uses it as
    // is. A converted image gets CI=1.
    [Fact]
    public void BuildImageHeader_GivenOrgPn_UsesIt()
    {
        var header = ContentFeatureBuilder.BuildImageHeader(new DlnaDeviceProfile(), "png", 512, 512, false, "PNG_LRG");

        Assert.Equal("DLNA.ORG_PN=PNG_LRG;DLNA.ORG_OP=00;DLNA.ORG_CI=1;" + ImageFlags, header);
    }

    // WebP has no DLNA profile, so the profile name is left out.
    [Fact]
    public void BuildImageHeader_UnknownContainer_OmitsProfileName()
    {
        var header = ContentFeatureBuilder.BuildImageHeader(new DlnaDeviceProfile(), "webp", 512, 512, true);

        Assert.Equal("DLNA.ORG_OP=00;DLNA.ORG_CI=0;" + ImageFlags, header);
    }
}
