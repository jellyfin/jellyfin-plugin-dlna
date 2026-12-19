namespace Jellyfin.Plugin.Dlna.Tests.Ssdp;

/// <summary>
/// SSDP messages in the shape renderers send them. Addresses and ids are dummy values.
/// </summary>
internal static class SsdpMessages
{
    public const string Location = "http://192.168.1.50:1400/xml/device_description.xml";

    public const string Usn = "uuid:RINCON_000E58A0B1C201400::urn:schemas-upnp-org:device:ZonePlayer:1";

    public const string MSearch =
        "M-SEARCH * HTTP/1.1\r\n"
        + "HOST: 239.255.255.250:1900\r\n"
        + "MAN: \"ssdp:discover\"\r\n"
        + "MX: 3\r\n"
        + "ST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n"
        + "\r\n";

    public const string NotifyAlive =
        "NOTIFY * HTTP/1.1\r\n"
        + "HOST: 239.255.255.250:1900\r\n"
        + "CACHE-CONTROL: max-age=1800\r\n"
        + "LOCATION: " + Location + "\r\n"
        + "NT: urn:schemas-upnp-org:device:ZonePlayer:1\r\n"
        + "NTS: ssdp:alive\r\n"
        + "SERVER: Linux UPnP/1.0 Sonos/57.3-77280 (ZPS1)\r\n"
        + "USN: " + Usn + "\r\n"
        + "\r\n";

    public const string NotifyByeBye =
        "NOTIFY * HTTP/1.1\r\n"
        + "HOST: 239.255.255.250:1900\r\n"
        + "NT: urn:schemas-upnp-org:device:ZonePlayer:1\r\n"
        + "NTS: ssdp:byebye\r\n"
        + "USN: " + Usn + "\r\n"
        + "\r\n";

    public const string SearchResponse =
        "HTTP/1.1 200 OK\r\n"
        + "CACHE-CONTROL: max-age=1800\r\n"
        + "EXT:\r\n"
        + "LOCATION: " + Location + "\r\n"
        + "SERVER: Linux UPnP/1.0 Sonos/57.3-77280 (ZPS1)\r\n"
        + "ST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n"
        + "USN: uuid:RINCON_000E58A0B1C201400::urn:schemas-upnp-org:device:MediaRenderer:1\r\n"
        + "\r\n";
}
