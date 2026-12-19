using System;
using System.Net;
using System.Net.Http;
using Rssdp.Infrastructure;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Ssdp;

/// <summary>
/// Tests for HttpResponseParser in Rssdp, which reads SSDP search responses. When the plugin sends
/// an M-SEARCH, each matching device answers with an HTTP style response over UDP that says where
/// to find its device description.
/// </summary>
public class HttpResponseParserTests
{
    private static string Header(HttpResponseMessage message, string name)
        => string.Join(",", message.Headers.GetValues(name));

    // A Sonos style answer to a search. .NET reads the SERVER header as a list of product names, so
    // it is compared through Headers.Server rather than as one string.
    [Fact]
    public void SearchResponse_ReadsStatusAndHeaders()
    {
        using var message = new HttpResponseParser().Parse(SsdpMessages.SearchResponse);

        Assert.Equal(HttpStatusCode.OK, message.StatusCode);
        Assert.Equal("OK", message.ReasonPhrase);
        Assert.Equal(new Version(1, 1), message.Version);
        Assert.Equal(SsdpMessages.Location, Header(message, "LOCATION"));
        Assert.Equal("urn:schemas-upnp-org:device:MediaRenderer:1", Header(message, "ST"));
        Assert.Equal("uuid:RINCON_000E58A0B1C201400::urn:schemas-upnp-org:device:MediaRenderer:1", Header(message, "USN"));
        Assert.Equal("Linux UPnP/1.0 Sonos/57.3-77280 (ZPS1)", message.Headers.Server.ToString());
        Assert.Equal(TimeSpan.FromSeconds(1800), message.Headers.CacheControl?.MaxAge);
    }

    // The UPnP spec requires an empty EXT header in search responses. It should be kept as an empty
    // value, not dropped.
    [Fact]
    public void EmptyExtHeader_IsPresent()
    {
        using var message = new HttpResponseParser().Parse(SsdpMessages.SearchResponse);

        Assert.True(message.Headers.Contains("EXT"));
        Assert.Equal(string.Empty, Header(message, "EXT"));
    }

    // A status other than 200 is read as sent.
    [Fact]
    public void NonOkStatus_IsRead()
    {
        using var message = new HttpResponseParser().Parse("HTTP/1.1 404 NotFound\r\n\r\n");

        Assert.Equal(HttpStatusCode.NotFound, message.StatusCode);
    }

    // A reason phrase can have several words. Before the fix only the first word was kept, so
    // Not Found became Not.
    [Theory]
    [InlineData("HTTP/1.1 404 Not Found\r\n\r\n", "Not Found")]
    [InlineData("HTTP/1.1 412 Precondition Failed\r\n\r\n", "Precondition Failed")]
    [InlineData("HTTP/1.1 200 OK\r\n\r\n", "OK")]
    public void MultiWordReasonPhrase_IsKeptWhole(string data, string expected)
    {
        using var message = new HttpResponseParser().Parse(data);

        Assert.Equal(expected, message.ReasonPhrase);
    }

    // A search response without the closing blank line still keeps its last header.
    [Fact]
    public void MissingClosingBlankLine_StillReadsLastHeader()
    {
        using var message = new HttpResponseParser().Parse("HTTP/1.1 200 OK\r\nST: upnp:rootdevice\r\nUSN: uuid:1234::upnp:rootdevice");

        Assert.Equal("uuid:1234::upnp:rootdevice", Header(message, "USN"));
    }

    // A null message is a programming error and throws ArgumentNullException.
    [Fact]
    public void Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new HttpResponseParser().Parse(null!));
    }

    // Each row is a response the parser must refuse: an empty string, no line breaks, a status line
    // with no status code, a status code that isn't a number, and a version with no HTTP/ in front.
    [Theory]
    [InlineData("")]
    [InlineData("HTTP/1.1 200 OK")]
    [InlineData("HTTP/1.1\r\n\r\n")]
    [InlineData("HTTP/1.1 abc OK\r\n\r\n")]
    [InlineData("HTTP1.1 200 OK\r\n\r\n")]
    public void Malformed_ThrowsArgumentException(string data)
    {
        Assert.ThrowsAny<ArgumentException>(() => new HttpResponseParser().Parse(data));
    }
}
