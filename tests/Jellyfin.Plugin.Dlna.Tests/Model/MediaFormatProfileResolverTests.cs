using Jellyfin.Plugin.Dlna.Model;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Model;

public class MediaFormatProfileResolverTests
{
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

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("opus", null, null)]
    [InlineData("wav", null, null)]
    [InlineData("lpcm", 22_050, 2)]
    public void ResolveAudioFormat_UnknownOrUnsupported_ReturnsNull(string? container, int? frequency, int? channels)
    {
        Assert.Null(MediaFormatProfileResolver.ResolveAudioFormat(container, null, frequency, channels));
    }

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

    [Theory]
    [InlineData("bmp")]
    [InlineData("webp")]
    [InlineData("")]
    public void ResolveImageFormat_UnknownContainer_ReturnsNull(string container)
    {
        Assert.Null(MediaFormatProfileResolver.ResolveImageFormat(container, 100, 100));
    }
}
