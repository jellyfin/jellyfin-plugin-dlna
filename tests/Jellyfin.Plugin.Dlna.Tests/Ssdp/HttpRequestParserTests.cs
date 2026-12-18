using System;
using System.Linq;
using System.Net.Http;
using Rssdp.Infrastructure;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Ssdp;

/// <summary>
/// Tests for HttpRequestParser in Rssdp, which reads SSDP messages. SSDP uses HTTP request syntax
/// sent over UDP. Devices send M-SEARCH to look for each other, and NOTIFY to announce that they
/// have joined (ssdp:alive) or left (ssdp:byebye) the network. The plugin finds renderers such as
/// Sonos speakers from these messages, so a parsing mistake here can make a device go missing. The
/// test messages are in SsdpMessages.
/// </summary>
public class HttpRequestParserTests
{
    private static string Header(HttpRequestMessage message, string name)
        => string.Join(",", message.Headers.GetValues(name));

    // An M-SEARCH looking for media renderers. The request target is *, and each header should be
    // read exactly as sent.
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

    // A Sonos style alive announcement. LOCATION is where the plugin fetches the device
    // description, USN is the device's unique id and CACHE-CONTROL max-age says how long the
    // announcement stays valid (1800 seconds).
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

    // A goodbye announcement, sent when a device leaves the network. The USN says which device
    // left.
    [Fact]
    public void NotifyByeBye_ReadsNtsAndUsn()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.NotifyByeBye);

        Assert.Equal("ssdp:byebye", Header(message, "NTS"));
        Assert.Equal(SsdpMessages.Usn, Header(message, "USN"));
    }

    // Header names are not case sensitive, so LOCATION and Location are the same header.
    [Fact]
    public void HeaderNames_AreCaseInsensitive()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.NotifyAlive);

        Assert.Equal(SsdpMessages.Location, Header(message, "Location"));
    }

    // Some devices end lines with a bare line feed instead of a carriage return and line feed. Both
    // should work.
    [Fact]
    public void LineFeedOnlyTerminators_AreAccepted()
    {
        var message = new HttpRequestParser().Parse(SsdpMessages.NotifyByeBye.Replace("\r\n", "\n", StringComparison.Ordinal));

        Assert.Equal("ssdp:byebye", Header(message, "NTS"));
        Assert.Equal(SsdpMessages.Usn, Header(message, "USN"));
    }

    // Spaces around a header value are removed.
    [Fact]
    public void ExtraWhitespaceAroundValues_IsTrimmed()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nNTS:    ssdp:alive   \r\n\r\n");

        Assert.Equal("ssdp:alive", Header(message, "NTS"));
    }

    // A line that starts with a space continues the header above it, which older HTTP allows. The
    // parser keeps it as a second value of that header, and the header after it is still read.
    [Fact]
    public void ContinuationLine_IsJoinedToPreviousHeader()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nX-TEST: first\r\n  second\r\nNTS: ssdp:alive\r\n\r\n");

        Assert.Equal(["first", "second"], message.Headers.GetValues("X-TEST").ToArray());
        Assert.Equal("ssdp:alive", Header(message, "NTS"));
    }

    // A comma separated header value is split into separate values.
    [Fact]
    public void CommaSeparatedValue_IsSplit()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nX-TEST: a,b\r\n\r\n");

        Assert.Equal(["a", "b"], message.Headers.GetValues("X-TEST").ToArray());
    }

    // A value of two quote marks with nothing between them reads as an empty value.
    [Fact]
    public void EmptyQuotedValue_IsEmpty()
    {
        var message = new HttpRequestParser().Parse("NOTIFY * HTTP/1.1\r\nX-TEST: \"\"\r\n\r\n");

        Assert.Equal(string.Empty, Header(message, "X-TEST"));
    }

    // HTTP headers end with a blank line, but some devices leave it off. The last header must
    // still be read. Before the fix the parser stopped one line early and dropped it, here NTS.
    [Theory]
    [InlineData("NOTIFY * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nNTS: ssdp:alive")]
    [InlineData("NOTIFY * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nNTS: ssdp:alive\r\n")]
    [InlineData("NOTIFY * HTTP/1.1\nHOST: 239.255.255.250:1900\nNTS: ssdp:alive")]
    public void MissingClosingBlankLine_StillReadsLastHeader(string data)
    {
        var message = new HttpRequestParser().Parse(data);

        Assert.Equal("ssdp:alive", Header(message, "NTS"));
        Assert.Equal("239.255.255.250:1900", Header(message, "HOST"));
    }

    // A null message is a programming error and throws ArgumentNullException.
    [Fact]
    public void Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new HttpRequestParser().Parse(null!));
    }

    // Each row is a message the parser must refuse with an ArgumentException: an empty string, a
    // message with no line breaks, a first line with only one part, and a version with no HTTP/ in
    // front.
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
