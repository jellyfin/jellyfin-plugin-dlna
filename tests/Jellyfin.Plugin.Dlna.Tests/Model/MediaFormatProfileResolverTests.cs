using Jellyfin.Plugin.Dlna.Model;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

/// <summary>
/// Tests for MediaFormatProfileResolver, which picks the DLNA profile name (DLNA.ORG_PN) for a
/// file. The name comes from the container and, for some formats, the bitrate, sample rate, channel
/// count or image size. Renderers such as Sonos check this name to decide whether they can play the
/// file, so a wrong or missing name can make a track show up but refuse to play.
/// </summary>
public class MediaFormatProfileResolverTests
{
    // Each row is (container, bitrate, sample rate, channels, expected profile).
    //
    // The paired rows check the cut-off points in the resolver. WMA is WMA_BASE up to 192,999 bits
    // per second and WMA_FULL from 193,000 or when the bitrate is unknown. AAC gets the _320
    // profile up to 320,000 bits per second. LPCM picks a profile from the sample rate and channel
    // count, and falls back to 48 kHz stereo when they are unknown. Container names are matched
    // without regard to case.
    [Theory]
    [InlineData("mp3", null, null, null, MediaFormatProfile.MP3)]
    [InlineData("MP3", 320_000, 44_100, 2, MediaFormatProfile.MP3)]
    [InlineData("flac", null, 96_000, 2, MediaFormatProfile.FLAC)]
    [InlineData("ogg", null, null, null, MediaFormatProfile.OGG)]
    [InlineData("oga", null, null, null, MediaFormatProfile.OGG)]
    [InlineData("asf", 128_000, null, null, MediaFormatProfile.WMA_BASE)]
    [InlineData("asf", 192_999, null, null, MediaFormatProfile.WMA_BASE)]
    [InlineData("asf", 193_000, null, null, MediaFormatProfile.WMA_FULL)]
    [InlineData("asf", null, null, null, MediaFormatProfile.WMA_FULL)]
    [InlineData("mp4", 320_000, null, null, MediaFormatProfile.AAC_ISO_320)]
    [InlineData("aac", 320_001, null, null, MediaFormatProfile.AAC_ISO)]
    [InlineData("mp4", null, null, null, MediaFormatProfile.AAC_ISO)]
    [InlineData("adts", 128_000, null, null, MediaFormatProfile.AAC_ADTS_320)]
    [InlineData("adts", null, null, null, MediaFormatProfile.AAC_ADTS)]
    [InlineData("lpcm", null, 44_100, 1, MediaFormatProfile.LPCM16_44_MONO)]
    [InlineData("lpcm", null, 44_100, 2, MediaFormatProfile.LPCM16_44_STEREO)]
    [InlineData("lpcm", null, 48_000, 1, MediaFormatProfile.LPCM16_48_MONO)]
    [InlineData("lpcm", null, 48_000, 2, MediaFormatProfile.LPCM16_48_STEREO)]
    [InlineData("lpcm", null, null, null, MediaFormatProfile.LPCM16_48_STEREO)]
    public void ResolveAudioFormat_KnownContainer_ReturnsProfile(string container, int? bitrate, int? frequency, int? channels, MediaFormatProfile expected)
    {
        Assert.Equal(expected, MediaFormatProfileResolver.ResolveAudioFormat(container, bitrate, frequency, channels));
    }

    // Formats with no DLNA profile give null, and the header is then sent without a DLNA.ORG_PN
    // part. LPCM at 22,050 Hz has no matching profile either.
    [Theory]
    [InlineData(null, null, null)]
    [InlineData("opus", null, null)]
    [InlineData("wav", null, null)]
    [InlineData("lpcm", 22_050, 2)]
    public void ResolveAudioFormat_UnknownOrUnsupported_ReturnsNull(string? container, int? frequency, int? channels)
    {
        Assert.Null(MediaFormatProfileResolver.ResolveAudioFormat(container, null, frequency, channels));
    }

    // Each row is (container, width, height, expected profile).
    //
    // JPEG has four size classes: thumbnail up to 160x160, small up to 640x480, medium up to
    // 1024x768 and large above that. The rows sit on each boundary. When the size is unknown the
    // resolver assumes small. PNG is a thumbnail at 160x160 or less and large otherwise.
    [Theory]
    [InlineData("jpg", 160, 160, MediaFormatProfile.JPEG_TN)]
    [InlineData("jpeg", 640, 480, MediaFormatProfile.JPEG_SM)]
    [InlineData("jpg", 1024, 768, MediaFormatProfile.JPEG_MED)]
    [InlineData("jpg", 1025, 768, MediaFormatProfile.JPEG_LRG)]
    [InlineData("JPG", null, null, MediaFormatProfile.JPEG_SM)]
    [InlineData("png", 160, 160, MediaFormatProfile.PNG_TN)]
    [InlineData("png", 512, 512, MediaFormatProfile.PNG_LRG)]
    [InlineData("png", null, null, MediaFormatProfile.PNG_LRG)]
    [InlineData("gif", 512, 512, MediaFormatProfile.GIF_LRG)]
    [InlineData("raw", null, null, MediaFormatProfile.RAW)]
    public void ResolveImageFormat_KnownContainer_ReturnsProfile(string container, int? width, int? height, MediaFormatProfile expected)
    {
        Assert.Equal(expected, MediaFormatProfileResolver.ResolveImageFormat(container, width, height));
    }

    // Image formats with no DLNA profile give null.
    [Theory]
    [InlineData("bmp")]
    [InlineData("webp")]
    [InlineData("")]
    public void ResolveImageFormat_UnknownContainer_ReturnsNull(string container)
    {
        Assert.Null(MediaFormatProfileResolver.ResolveImageFormat(container, 100, 100));
    }
}
