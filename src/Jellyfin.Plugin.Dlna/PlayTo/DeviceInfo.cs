using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Dlna.Common;
using Jellyfin.Plugin.Dlna.Model;

namespace Jellyfin.Plugin.Dlna.PlayTo;

/// <summary>
/// Defines the <see cref="DeviceInfo" />.
/// </summary>
public class DeviceInfo
{
    private string _baseUrl = string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceInfo"/> class.
    /// </summary>
    public DeviceInfo()
    {
        UUID = string.Empty;
        Name = "Generic Device";
        FriendlyName = string.Empty;
        RoomName = string.Empty;
        ModelName = string.Empty;
        ModelNumber = string.Empty;
        ModelDescription = string.Empty;
        ModelUrl = string.Empty;
        Manufacturer = string.Empty;
        ManufacturerUrl = string.Empty;
        SerialNumber = string.Empty;
        PresentationUrl = string.Empty;
        Services = [];
    }

    /// <summary>
    /// Gets or sets the UUID.
    /// </summary>
    public string UUID { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the raw <c>friendlyName</c> reported in the device description.
    /// </summary>
    public string FriendlyName { get; set; }

    /// <summary>
    /// Gets or sets the <c>roomName</c> reported in the device description (e.g. by Sonos devices).
    /// </summary>
    public string RoomName { get; set; }

    /// <summary>
    /// Gets or sets the model name.
    /// </summary>
    public string ModelName { get; set; }

    /// <summary>
    /// Gets or sets the model number.
    /// </summary>
    public string ModelNumber { get; set; }

    /// <summary>
    /// Gets or sets the model description.
    /// </summary>
    public string ModelDescription { get; set; }

    /// <summary>
    /// Gets or sets the model URL.
    /// </summary>
    public string ModelUrl { get; set; }

    /// <summary>
    /// Gets or sets the manufacturer.
    /// </summary>
    public string Manufacturer { get; set; }

    /// <summary>
    /// Gets or sets the manufacturer URL.
    /// </summary>
    public string ManufacturerUrl { get; set; }

    /// <summary>
    /// Gets or sets the serial number.
    /// </summary>
    public string SerialNumber { get; set; }

    /// <summary>
    /// Gets or sets the presentation URL.
    /// </summary>
    public string PresentationUrl { get; set; }

    /// <summary>
    /// Gets or sets the base URL.
    /// </summary>
    public string BaseUrl
    {
        get => _baseUrl;
        set => _baseUrl = value;
    }

    /// <summary>
    /// Gets or sets the base <see cref="Uri"/> that relative URLs of the device description are resolved against.
    /// </summary>
    /// <remarks>
    /// This is the <c>URLBase</c> element of the device description if it provides one, otherwise the URL the
    /// description was retrieved from, as required by the UPnP Device Architecture. Unlike <see cref="BaseUrl"/>
    /// it keeps the path of the description, so relative URLs resolve to the directory serving the description.
    /// </remarks>
    public Uri? BaseUri { get; set; }

    /// <summary>
    /// Gets or sets the icon.
    /// </summary>
    public DeviceIcon? Icon { get; set; }

    /// <summary>
    /// Gets or sets the device services.
    /// </summary>
    public IReadOnlyList<DeviceService> Services { get; set; }

    /// <summary>
    /// Gets the <see cref="DeviceIdentification"/>.
    /// </summary>
    /// <returns>The <see cref="DeviceIdentification"/>.</returns>
    public DeviceIdentification ToDeviceIdentification()
    {
        return new DeviceIdentification
        {
            Manufacturer = Manufacturer,
            ModelName = ModelName,
            ModelNumber = ModelNumber,
            FriendlyName = Name,
            ManufacturerUrl = ManufacturerUrl,
            ModelUrl = ModelUrl,
            ModelDescription = ModelDescription,
            SerialNumber = SerialNumber
        };
    }
}
