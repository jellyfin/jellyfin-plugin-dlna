using Jellyfin.Plugin.Dlna.Model;
using MediaBrowser.Model.Dlna;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

public class ContentFeatureBuilderTests
{
    private const long OneHour = 36_000_000_000;

    // Streaming, background and interactive transfer modes plus DLNA 1.5
    private const string AudioFlags = "DLNA.ORG_FLAGS=01D00000000000000000000000000000";

    // Background and interactive transfer modes plus DLNA 1.5
    private const string ImageFlags = "DLNA.ORG_FLAGS=00D00000000000000000000000000000";

    [Fact]
    public void BuildAudioHeader_DirectMp3_HasProfileByteSeekAndNativeConversion()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 320_000, 44_100, 2, 16, true, OneHour, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_PN=MP3;DLNA.ORG_OP=01;DLNA.ORG_CI=0;" + AudioFlags, header);
    }

    [Fact]
    public void BuildAudioHeader_LiveStreamWithoutRuntime_AllowsNoSeeking()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 128_000, 44_100, 2, null, true, null, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_PN=MP3;DLNA.ORG_OP=00;DLNA.ORG_CI=0;" + AudioFlags, header);
    }

    [Fact]
    public void BuildAudioHeader_Transcoded_HasTimeSeekAndTranscodedConversion()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 320_000, 44_100, 2, null, false, OneHour, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_PN=MP3;DLNA.ORG_OP=10;DLNA.ORG_CI=1;" + AudioFlags, header);
    }

    [Fact]
    public void BuildAudioHeader_TranscodedWithByteSeekProfile_HasBothSeekModes()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "mp3", "mp3", 320_000, 44_100, 2, null, false, OneHour, TranscodeSeekInfo.Bytes);

        Assert.Contains(";DLNA.ORG_OP=11;", header, System.StringComparison.Ordinal);
    }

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

    [Fact]
    public void BuildAudioHeader_UnknownContainer_OmitsProfileName()
    {
        var header = ContentFeatureBuilder.BuildAudioHeader(
            new DlnaDeviceProfile(), "opus", "opus", 128_000, 48_000, 2, null, true, OneHour, TranscodeSeekInfo.Auto);

        Assert.Equal("DLNA.ORG_OP=01;DLNA.ORG_CI=0;" + AudioFlags, header);
    }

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

    [Fact]
    public void BuildImageHeader_SmallJpeg_HasThumbnailProfileAndNoSeeking()
    {
        var header = ContentFeatureBuilder.BuildImageHeader(new DlnaDeviceProfile(), "jpg", 160, 120, true);

        Assert.Equal("DLNA.ORG_PN=JPEG_TN;DLNA.ORG_OP=00;DLNA.ORG_CI=0;" + ImageFlags, header);
    }

    [Fact]
    public void BuildImageHeader_GivenOrgPn_UsesIt()
    {
        var header = ContentFeatureBuilder.BuildImageHeader(new DlnaDeviceProfile(), "png", 512, 512, false, "PNG_LRG");

        Assert.Equal("DLNA.ORG_PN=PNG_LRG;DLNA.ORG_OP=00;DLNA.ORG_CI=1;" + ImageFlags, header);
    }

    [Fact]
    public void BuildImageHeader_UnknownContainer_OmitsProfileName()
    {
        var header = ContentFeatureBuilder.BuildImageHeader(new DlnaDeviceProfile(), "webp", 512, 512, true);

        Assert.Equal("DLNA.ORG_OP=00;DLNA.ORG_CI=0;" + ImageFlags, header);
    }
}
