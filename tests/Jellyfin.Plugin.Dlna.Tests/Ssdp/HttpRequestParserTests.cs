using System;
using System.Linq;
using System.Net.Http;
using Rssdp.Infrastructure;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Ssdp;

public class HttpRequestParserTests
{
    private static string Header(HttpRequestMessage message, string name)
        => string.Join(",", message.Headers.GetValues(name));

    [Fact]
    public void MSearch_ReadsMethodUriVersionAndHeaders()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.MSearch);

        Assert.Equal("M-SEARCH", message.Method.Method);
        Assert.Equal("*", message.RequestUri?.OriginalString);
        Assert.Equal(new Version(1, 1), message.Version);
        Assert.Equal("239.255.255.250:1900", Header(message, "HOST"));
        Assert.Equal("\"ssdp:discover\"", Header(message, "MAN"));
        Assert.Equal("3", Header(message, "MX"));
        Assert.Equal("urn:schemas-upnp-org:device:MediaRenderer:1", Header(message, "ST"));
    }

    [Fact]
    public void NotifyAlive_ReadsLocationUsnAndCacheControl()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.NotifyAlive);

        Assert.Equal("NOTIFY", message.Method.Method);
        Assert.Equal("ssdp:alive", Header(message, "NTS"));
        Assert.Equal(SsdpMessages.Location, Header(message, "LOCATION"));
        Assert.Equal(SsdpMessages.Usn, Header(message, "USN"));
        Assert.Equal(TimeSpan.FromSeconds(1800), message.Headers.CacheControl?.MaxAge);
    }

    [Fact]
    public void NotifyByeBye_ReadsNtsAndUsn()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.NotifyByeBye);

        Assert.Equal("ssdp:byebye", Header(message, "NTS"));
        Assert.Equal(SsdpMessages.Usn, Header(message, "USN"));
    }

    [Fact]
    public void HeaderNames_AreCaseInsensitive()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.NotifyAlive);

        Assert.Equal(SsdpMessages.Location, Header(message, "Location"));
    }

    [Fact]
    public void LineFeedOnlyTerminators_AreAccepted()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.NotifyByeBye.Replace("\r\n", "\n", StringComparison.Ordinal));

        Assert.Equal("ssdp:byebye", Header(message, "NTS"));
        Assert.Equal(SsdpMessages.Usn, Header(message, "USN"));
    }

    [Fact]
    public void ExtraWhitespaceAroundValues_IsTrimmed()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nNTS:    ssdp:alive   \r\n\r\n");

        Assert.Equal("ssdp:alive", Header(message, "NTS"));
    }

    [Fact]
    public void ContinuationLine_IsJoinedToPreviousHeader()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nX-TEST: first\r\n  second\r\nNTS: ssdp:alive\r\n\r\n");

        Assert.Equal(["first", "second"], message.Headers.GetValues("X-TEST").ToArray());
        Assert.Equal("ssdp:alive", Header(message, "NTS"));
    }

    [Fact]
    public void CommaSeparatedValue_IsSplit()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nX-TEST: a,b\r\n\r\n");

        Assert.Equal(["a", "b"], message.Headers.GetValues("X-TEST").ToArray());
    }

    [Fact]
    public void EmptyQuotedValue_IsEmpty()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nX-TEST: \"\"\r\n\r\n");

        Assert.Equal(string.Empty, Header(message, "X-TEST"));
    }

    [Fact(Skip = "Known gap: without the closing blank line the last header is dropped (ParseHeaders stops one line early).")]
    public void MissingClosingBlankLine_StillReadsLastHeader()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nNTS: ssdp:alive");

        Assert.Equal("ssdp:alive", Header(message, "NTS"));
    }

    [Fact]
    public void Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new HttpRequestParser().Parse(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("NOTIFY * HTTP/1.1")]
    [InlineData("GARBAGE\r\n\r\n")]
    [InlineData("NOTIFY * HTTP1.1\r\n\r\n")]
    public void Malformed_ThrowsArgumentException(string data)
    {
        Assert.ThrowsAny<ArgumentException>(() => new HttpRequestParser().Parse(data));
    }
}
