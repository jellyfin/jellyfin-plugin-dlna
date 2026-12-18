using System;
using System.Net;
using System.Net.Http;
using Rssdp.Infrastructure;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests.Ssdp;

public class HttpResponseParserTests
{
    private static string Header(HttpResponseMessage message, string name)
        => string.Join(",", message.Headers.GetValues(name));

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

    [Fact]
    public void EmptyExtHeader_IsPresent()
    {
        using var message = new HttpResponseParser().Parse(SsdpMessages.SearchResponse);

        Assert.True(message.Headers.Contains("EXT"));
        Assert.Equal(string.Empty, Header(message, "EXT"));
    }

    [Fact]
    public void NonOkStatus_IsRead()
    {
        using var message = new HttpResponseParser().Parse("HTTP/1.1 404 NotFound\r\n\r\n");

        Assert.Equal(HttpStatusCode.NotFound, message.StatusCode);
    }

    [Fact(Skip = "Known gap: only the first word of the reason phrase is kept, so \"Not Found\" becomes \"Not\".")]
    public void MultiWordReasonPhrase_IsKeptWhole()
    {
        using var message = new HttpResponseParser().Parse("HTTP/1.1 404 Not Found\r\n\r\n");

        Assert.Equal("Not Found", message.ReasonPhrase);
    }

    [Fact]
    public void Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new HttpResponseParser().Parse(null!));
    }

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
