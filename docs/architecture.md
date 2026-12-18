# Jellyfin DLNA plugin: architecture

This document provides an introduction to the Jellyfin DLNA plugin's code. This document follows [overview](overview.md), which explains DLNA itself, what the plugin does, and the terms used here (SSDP, SOAP, DIDL-Lite, renderer, control point). This document describes the plugin's components, what they do, and at a high level, how.

**Based on:** jellyfin-plugin-dlna `master` at `cc2d0d6` (2026-10-17). Release `v14` has the same structure. Everything here was read in the source and hasn't been checked on a running server. File paths are relative to `src/`.

This document was written by Claude and reviewed and edited by a person.

---

## 1. The big picture

The plugin is one Jellyfin plugin made of four .NET 10 assemblies. Jellyfin loads all four from the plugin's folder (`build.yaml` lists them as `artifacts`).

```
                        ┌──────────────────────── Jellyfin server (host) ───────────────────────┐
                        │ library, users, sessions, media sources, ffmpeg (transcode manager),  │
                        │ StreamBuilder + DeviceProfile classes, network manager, HTTP server   │
                        └───────────────▲──────────────────────▲──────────────────────▲─────────┘
                                        │ services (DI)        │                      │
┌───────────────────────────────────────┴──────────┐  ┌────────┴────────────────┐  ┌──┴──────────────┐
│ Jellyfin.Plugin.Dlna  (the plugin)               │  │ Jellyfin.Plugin.Dlna    │  │ Rssdp           │
│  startup, settings, profile manager,             │─▶│ .Playback               │  │ SSDP sockets,   │
│  media server (description, ContentDirectory,    │  │  /Dlna/Audio, /Dlna/    │  │ announce,       │
│  ConnectionManager, MediaReceiverRegistrar),     │  │  Videos stream          │  │ search, listen  │
│  DIDL builder, Play To, admin API, UI page       │─▶│  endpoints              │  └──▲──────────────┘
└────────────┬──────────────────────────────┬──────┘  └────────┬────────────────┘     │
             │                              └──────────────────┼──────────────────────┘
             ▼                                                 ▼
┌──────────────────────────────────────────────────────────────────────┐
│ Jellyfin.Plugin.Dlna.Model                                            │
│  profile classes (DlnaDeviceProfile, identification), DLNA flags,     │
│  MIME types, DLNA.ORG_PN resolver, contentFeatures builder,           │
│  search/sort parsers, interfaces (IDlnaManager, IDeviceDiscovery)     │
└──────────────────────────────────────────────────────────────────────┘
```

Project references: `Jellyfin.Plugin.Dlna` → `.Playback`, `.Model`, `Rssdp`; `.Playback` → `.Model`. All four take the Jellyfin NuGet packages (`Jellyfin.Controller`, `Jellyfin.Model`, plus `Jellyfin.Extensions` or `Jellyfin.Common` where needed) at version `12.*`.

The plugin plays four roles on the network, each with its own code path:

| Role | Who starts it | Code |
|---|---|---|
| Announce the server | The plugin, on a timer | `Main/DlnaHost` + `Rssdp/SsdpDevicePublisher` |
| Media server (answer browse requests) | A device on the network | `Api/DlnaServerController` → `ContentDirectory`, `ConnectionManager`, `MediaReceiverRegistrar` → `Didl/DidlBuilder` |
| Stream the media | A device fetching a `<res>` address | `.Playback` controllers → `AudioHelper` / `StreamingHelpers` → Jellyfin's transcode manager |
| Control renderers (Play To) | A Jellyfin user casting | `Ssdp/DeviceDiscovery` → `PlayTo/PlayToManager` → `PlayToSession` + `Device` |

---

## 2. How Jellyfin loads the plugin

Three classes plug the code into Jellyfin's standard plugin hooks:

- **`DlnaPlugin`** (`DlnaPlugin.cs`): the plugin class (`BasePlugin<DlnaPluginConfiguration>`). It gives the plugin's id (`33EBA9CD-...`), name and description, and registers the settings page (`Configuration/config.html` and `config.js`, embedded resources). It keeps a static `Instance` so that other classes can read the current settings.
- **`DlnaServiceRegistrator`** (`DlnaServiceRegistrator.cs`): Jellyfin calls this at startup to add the plugin's services to dependency injection. It registers:
  - a named `HttpClient` (`NamedClient.Dlna`) with a 30-second timeout and UPnP-style `User-Agent`, `CPFN.UPNP.ORG` and `FriendlyName.DLNA.ORG` headers, used for all requests to renderers;
  - singletons: `DlnaLocalization`, `IDlnaManager` → `DlnaManager`, `IDeviceDiscovery` → `DeviceDiscovery`, `IContentDirectory`, `IConnectionManager`, `IMediaReceiverRegistrar`, and one shared `SsdpCommunicationsServer` (the UDP sockets);
  - `AudioHelper` (scoped, per request);
  - the hosted service `DlnaHost`.
  ASP.NET finds the controllers in all four assemblies by itself.
- **`DlnaHost`** (`Main/DlnaHost.cs`): an `IHostedService`, started and stopped with the server. See section 3.1.

The plugin's embedded resources are the settings page, the server icons (`Images/`), the translations (`Localization/*.json`) and the shipped device profiles (`Profiles/Xml/*.xml`).

---

## 3. Jellyfin.Plugin.Dlna (the plugin)

This is the main assembly. It is grouped by job.

### 3.1 Startup and settings: `Main/`, `Configuration/`

**`DlnaHost.StartAsync`**:
1. Stops at once, logging an error, if Jellyfin listens on HTTPS and requires it, because DLNA can't use HTTPS.
2. Calls `DlnaManager.InitProfilesAsync()` to write out the shipped profiles and load all profiles (section 3.2).
3. Calls `ReloadComponents()`, which:
   - starts `DeviceDiscovery` (SSDP listening and searching);
   - creates the `SsdpDevicePublisher` once and registers the server on each usable interface (`RegisterServerEndpoints`). Usable means internal, IPv4, multicast-capable and not loopback, falling back to IPv4 loopback if none qualify. For each interface it publishes a root `MediaServer:1` device with a `LOCATION` of `http://<ip>:<http port><base URL>/dlna/<udn>/description.xml`. The `udn` comes from the server's `SystemId`. The root device has three embedded services: ContentDirectory, ConnectionManager and Microsoft's MediaReceiverRegistrar. If Blast Alive Messages is on, the publisher sends `ssdp:alive` every Alive Message Interval;
   - starts or stops `PlayToManager` depending on Enable Play To.
4. Subscribes to `NamedConfigurationUpdated`, so saving the plugin's settings calls `ReloadComponents()` again without a restart.

`StopAsync` sends `ssdp:byebye` through the publisher and disposes everything.

**`DlnaPluginConfiguration`** holds the six settings (`EnablePlayTo`, `ClientDiscoveryIntervalSeconds`, `BlastAliveMessages`, `AliveMessageIntervalSeconds`, `SendOnlyMatchedHost`, `DefaultUserId`). Jellyfin saves them as `plugins/configurations/Jellyfin.Plugin.Dlna.xml`. `config.html`/`config.js` is the dashboard page that edits them through Jellyfin's standard plugin configuration API.

### 3.2 Device profiles: `DlnaManager.cs`, `Profiles/`

**`DlnaManager`** (implements `IDlnaManager` from `.Model`) owns every device profile.

- **Loading.** `InitProfilesAsync` copies each embedded `Profiles/Xml/*.xml` to `<plugin folder>/profiles/`, skipping files that already exist. It then reads the user folder `<plugin configurations>/dlna/user/` and the system folder into a dictionary keyed by file path. Each file is deserialised with Jellyfin's `IXmlSerializer` into a `DlnaDeviceProfile`. If that fails, it retries after removing empty attributes and lowercasing `Http`/`HLS` protocol values, so older 10.8 profiles still load. A profile's id is the MD5 of its lowercased path. Profiles without an `<Identification>` get a startup warning, because they can never match.
- **Matching.** `GetProfile(DeviceIdentification)` is used for Play To renderers. It compares the fields from the renderer's description XML (friendly name, manufacturer, model and so on) with the profile's `<Identification>`. `GetProfile(IHeaderDictionary)` is used for devices that call the server. It compares HTTP request headers with `<Identification><Headers>`. Both walk the profiles with user profiles first, then system, each by name, and return the first match. Every caller falls back to `GetDefaultProfile()`, which returns a new `DefaultProfile`, the "Generic Device" defined in C# in `Profiles/DefaultProfile.cs`. The shipped `Default.xml` is never used as the fallback.
- **Editing.** `CreateProfile`, `UpdateProfile` and `DeleteProfile` write to or delete from the user folder and update the in-memory dictionary. System profiles can't be edited or deleted. These methods are exposed by `Api/DlnaController` (section 3.8).
- **Server description.** `GetServerDescriptionXml(headers, ...)` picks a profile from the request headers and hands it to `Server/DescriptionXmlBuilder`.

The profile class itself, `DlnaDeviceProfile`, lives in `.Model` (section 4).

### 3.3 SSDP glue: `Ssdp/`

- **`DeviceDiscovery`** (implements `IDeviceDiscovery`) wraps Rssdp's `SsdpDeviceLocator`. It starts the locator only when something listens to its events (`PlayToManager` is the only listener). It sends an `M-SEARCH` 5 seconds after start and then every Client Discovery Interval. It turns Rssdp's `DeviceAvailable`/`DeviceUnavailable` into `DeviceDiscovered`/`DeviceLeft` events carrying a `UpnpDeviceInfo` (description address, SSDP headers, sender's IP).
- **`SsdpExtensions`** holds small helpers for reading SSDP headers.

The server's own announcements don't go through here. `DlnaHost` drives `SsdpDevicePublisher` directly.

### 3.4 The media server's HTTP surface: `Api/DlnaServerController.cs`, `Server/`, `Service/`, `Eventing/`

**`DlnaServerController`** is routed at `/Dlna` with Jellyfin's `AnonymousLanAccessPolicy`, so devices on the LAN can use it without logging in. It serves:

| Path (under `/Dlna/{serverId}/`) | Method | What it does |
|---|---|---|
| `description.xml` | GET | Device description, built by `DescriptionXmlBuilder` for the profile matched from the request headers |
| `ContentDirectory`, `ConnectionManager`, `MediaReceiverRegistrar` (several aliases) | GET | Each service's SCPD, its list of actions and state variables |
| `.../Control` | POST | SOAP action calls, passed to the matching service's `ProcessControlRequestAsync` |
| `.../Events` | SUBSCRIBE / UNSUBSCRIBE | GENA update event subscriptions |
| `icons/{file}` (also `/Dlna/icons/{file}`) | GET | Server icons from embedded resources |

**`DescriptionXmlBuilder`** writes the UPnP device description. Its identity fields come from the matched profile: `FriendlyName` (with `${HostName}` replaced by the server name), `Manufacturer`, `ModelName`, `ModelNumber`, `SerialNumber`, `SonyAggregationFlags` and extra root attributes (`XmlRootAttributes`). This is how a profile can make Jellyfin present itself the way a fussy device expects, for example as a Windows media server to an Xbox. It also lists icons and services.

**`Service/`** is the shared SOAP machinery:
- `BaseService` is the base class for the three services. It gives each one a `DlnaEventManager` for subscriptions.
- `BaseControlHandler` parses the SOAP envelope (`XmlReader`, finds `Body` and the action element, reads the arguments into a dictionary) and writes the `...Response` envelope. Each service's `ControlHandler` overrides `WriteResult(methodName, params, writer)`. Errors become SOAP faults through `ControlErrorHandler`. A control point that hangs up mid-request is logged at debug level only.
- `ServiceXmlBuilder` and each service's `ServiceActionListBuilder`/`*XmlBuilder` write the SCPD documents. They're static descriptions.

**`Eventing/`** (`DlnaEventManager`, `EventSubscription`) accepts, renews and cancels GENA subscriptions and stores them with their timeouts. Nothing in the plugin ever sends `NOTIFY` messages to subscribers, so subscribing succeeds but no events follow.

### 3.5 The three services

**ContentDirectory** (`ContentDirectory/`). This is the biggest part of the server side.
- `ContentDirectoryService.ProcessControlRequestAsync` matches a profile from the request headers, works out the server address from the request URL, picks the user (profile `UserId` → Default User setting → first admin → first user) and creates a `ControlHandler` for that one request. `SystemUpdateId` is derived from the current time (year + day of year + hour), not from library changes.
- `ControlHandler` (about 1,700 lines) handles the actions `GetSearchCapabilities`, `GetSortCapabilities`, `GetSystemUpdateID`, `Browse`, `Search`, `X_GetFeatureList`/`GetFeatureList` (Samsung), `X_SetBookmark` (Samsung resume position) and `X_BrowseByLetter`.
  - **Object ids.** The root is `0` (see `DidlBuilder.IsIdRoot`). Other ids are a Jellyfin item GUID in `N` format, optionally preceded by a `StubType` and `_` (for example `albums_<guid>`), and optionally followed by `_<ancestor guid>` to keep listings scoped to the library the user browsed in from. `ServerItem` pairs a `BaseItem` with its stub type and ancestor. MediaMonkey's odd `Params=` ids are handled too.
  - **Stub folders.** `StubType` lists the virtual folders the server invents inside libraries: Latest, Playlists, Albums, AlbumArtists, Artists, Songs, Genres, the favourite folders, Continue Watching, Next Up, Movies, Series and others. `GetMusicFolders`, `GetMovieFolders` and `GetTvFolders` build them per collection type. Live TV channels get their own listing. Everything else is the user's normal Jellyfin folder tree.
  - **Browse.** `HandleBrowse` reads `ObjectID`, `BrowseFlag`, `Filter`, `SortCriteria`, `StartingIndex` and `RequestedCount` (capped at 200). It resolves the object, asks Jellyfin's library manager for children with the user's permissions, counts children for containers (at most 4 count queries run in parallel), and writes a DIDL-Lite document through `DidlBuilder`. The result goes back with `NumberReturned`, `TotalMatches` and `UpdateID`.
  - **Search** works the same way, using `SearchCriteria` from `.Model` to turn the UPnP search string into item type filters.
- `StubType.cs`, `ServerItem.cs`, `ContentDirectoryXmlBuilder.cs` and `ServiceActionListBuilder.cs` are supporting types and the SCPD.

**ConnectionManager** (`ConnectionManager/`). `GetProtocolInfo` returns the matched profile's `ProtocolInfo` string as `Source` and an empty `Sink`. Nothing else is implemented.

**MediaReceiverRegistrar** (`MediaReceiverRegistrar/`). Microsoft's service. `IsAuthorized` and `IsValidated` always answer `1`, which is all Windows Media Player and Xbox need.

### 3.6 Building DIDL-Lite: `Didl/`

**`DidlBuilder`** turns Jellyfin items into DIDL-Lite XML. Both the ContentDirectory (browse results) and Play To (the metadata sent with `SetAVTransportURI`) use it.

- **`WriteFolderElement`** writes a `<container>` with id, parent id, child count, title (stub folders get translated names through `DlnaLocalization`), class and cover art.
- **`WriteItemElement`** writes an `<item>`:
  - common fields: title, date, genres, studios, description, people (up to 6 per item), album, album artist and track number;
  - `upnp:class`, set by `WriteObjectClass`: for example `object.item.audioItem.musicTrack`, `object.item.videoItem.movie`, `object.container.album.musicAlbum`;
  - cover art: `upnp:albumArtURI` and image `<res>` elements, sized by the profile's album art limits, with addresses to Jellyfin's image API;
  - one `<res>` per stream, written by `AddAudioResource` and `AddVideoResource`. To decide the stream, `ResolveStreamInfo` gets the item's media sources from Jellyfin and runs **Jellyfin's `StreamBuilder`** with the device profile (`GetOptimalAudioStream`/`GetOptimalVideoStream`). The result says direct play, direct stream or transcode, plus container, codecs and bitrate. If the builder offers a direct stream in a container the profile doesn't accept, the plugin asks again with direct stream turned off, so it transcodes. The `<res>` address comes from `StreamInfo.ToDlnaUrl` (`Extensions/StreamInfoExtensions.cs`), which points at `/dlna/audio/{id}/stream{.ext}?...` or `/dlna/videos/{id}/stream{.ext}?...` with the stream decisions in the query string. HLS stream addresses use Jellyfin core's own HLS URLs. The `protocolInfo` and the DLNA flags come from `ContentFeatureBuilder` in `.Model`. Video items can also get subtitle `<res>` elements or `sec:CaptionInfo` elements, depending on the profile's subtitle methods;
  - Samsung bookmark info, for resume position, when the profile asks for it.
- **`GetItemDidl`** wraps a single item in a full DIDL-Lite document for Play To.
- **`Filter`** handles the `Filter` argument of Browse, which says which optional properties to include.

### 3.7 Play To: `PlayTo/`

Play To makes renderers on the network appear as Jellyfin sessions that users can cast to.

- **`PlayToManager`** listens to `DeviceDiscovery.DeviceDiscovered`. For each announcement whose `USN` or `NT` mentions `MediaRenderer:`, it:
  1. skips devices that already have a session, unless the device's address changed, in which case the old session is ended and rebuilt;
  2. calls Jellyfin's `ISessionManager.LogSessionActivity("DLNA", ...)` with the device's UUID, which creates a Jellyfin session;
  3. builds a `Device` from the renderer's description XML (`Device.CreateuPnpDeviceAsync`);
  4. creates a `PlayToSession` and attaches it to the session as its controller;
  5. matches a profile and reports the session's capabilities to Jellyfin: playable media types from the profile's `SupportedMediaTypes`, and supported commands (volume, mute, audio and subtitle track, `PlayMediaSource`).
  Jellyfin clients then show the session as a cast target.
- **`Device`** is the renderer as seen from Jellyfin.
  - `CreateuPnpDeviceAsync` downloads the description XML into `DeviceInfo` (name, manufacturer, model, serial, base URL, services, icon). It also downloads the SCPD of AVTransport and RenderingControl and parses them with `TransportCommands`, so the plugin knows the exact actions and arguments the device supports.
  - Methods such as `SetAvTransport`, `SetNextAvTransport`, `SetPlay`, `SetPause`, `SetStop`, `Seek`, `SetVolume`, `Mute` and `Unmute` build SOAP bodies with `TransportCommands.BuildPost` and send them with `DlnaHttpClient`.
  - A timer polls the renderer: `GetTransportInfo`, then position and media info, about every 10 seconds while active, faster right after a change, and volume and mute about every 5 seconds when needed. It turns the answers into `PlaybackStart`, `PlaybackProgress`, `PlaybackStopped` and `MediaChanged` events. The plugin learns about renderer state only by polling. It doesn't subscribe to renderer events.
- **`DlnaHttpClient`** sends `GET` (for descriptions) and SOAP `POST` (with the `SOAPACTION` header) using the named HTTP client. It parses UPnP error codes from fault replies and logs short excerpts of failed responses.
- **`PlayToSession`** implements Jellyfin's `ISessionController`, so Jellyfin hands it play, playstate and general commands.
  - `SendPlayCommand` turns the requested item ids into a `_playlist` of `PlaylistItem`s. Each item gets a stream decided by `StreamBuilder` and the profile (`PlaylistItemFactory`, `GetPlaylistItem`), a stream URL (`ToDlnaUrl`) and DIDL metadata (`DidlBuilder.GetItemDidl`). It then calls `SetAvTransport` and `SetPlay` for the current item.
  - When the renderer reports that it's playing the current track, it announces the next one with `SetNextAVTransportURI`. If the renderer refuses, the plugin advances the queue itself when the track stops.
  - Seeking is done either by the renderer (`Seek`) or, for transcoded streams, by restarting the stream at a new start time (`EnableClientSideSeek`).
  - Audio or subtitle track changes rebuild the stream and resume at the same position.
  - It reports start, progress and stop to `ISessionManager`, so Jellyfin's now playing, played state and resume positions work.
  - It ends the session when the device leaves the network or stops answering.
- **Supporting types**: `DeviceInfo`, `TransportState`, `PlaylistItem`, `UBaseObject` (DIDL read back from the renderer), `UpnpContainer`, `uPnpNamespaces`, and the event args classes.

### 3.8 Admin API, translations, misc

- **`Api/DlnaController`** is the admin-only profile API (`RequiresElevation`): `ProfileInfos`, `Profiles/Default`, and `Profiles/{id}` for GET, POST and DELETE, plus POST `Profiles`. The class has no `[Route]` attribute, so the paths sit at the server root rather than under `/Dlna`. Nothing in the web dashboard calls it now.
- **`Api/HttpSubscribeAttribute`, `HttpUnsubscribeAttribute`** teach ASP.NET the `SUBSCRIBE` and `UNSUBSCRIBE` HTTP methods.
- **`Localization/DlnaLocalization`** translates the names of the stub folders (Albums, Album Artists, Favourite Songs and so on) using the server's UI culture, falling back to en-US. Translations ship for 14 languages.
- **`Common/`** holds plain data classes for describing UPnP services (`DeviceService`, `ServiceAction`, `Argument`, `StateVariable`, `DeviceIcon`).
- **`ControlRequest`, `ControlResponse`, `EventSubscriptionResponse`** and the `I*` service interfaces are glue between the controller and the services.
- **`Extensions/`**: `StreamInfoExtensions` builds stream URLs, and `StringExtensions` holds small helpers.

---

## 4. Jellyfin.Plugin.Dlna.Model

This assembly holds data types and pure helpers, with no network or startup code. Both the plugin and `.Playback` reference it.

- **Profiles**
  - `DlnaDeviceProfile` (XML root `<Profile>`) extends Jellyfin core's `MediaBrowser.Model.Dlna.DeviceProfile`. Core supplies the media rules (`DirectPlayProfiles`, `TranscodingProfiles`, `ContainerProfiles`, `CodecProfiles`, `SubtitleProfiles`, bitrate limits), which are the same classes Jellyfin's own apps send to the server. The DLNA class adds identification, the identity the server presents (`FriendlyName`, `Manufacturer` and so on), DIDL options (album art size and `AlbumArtPn`, single album art or subtitle limits, plain folders or video items), `ProtocolInfo`, `XmlRootAttributes`, `SonyAggregationFlags`, `TimelineOffsetSeconds`, `UserId`, `EnableMSMediaReceiverRegistrar`, `IgnoreTranscodeByteRangeRequests` and `ResponseProfiles`. It also has helpers that pick a transcoding or response profile for a given container and codec.
  - `DeviceIdentification`, `HttpHeaderInfo` and `HeaderMatchType` are the matching rules.
  - `ResponseProfile` overrides the MIME type or `orgPn` advertised for particular outputs.
  - `XmlAttribute` holds extra root attributes.
  - `DeviceProfileInfo` and `DeviceProfileType` (System or User) are what the profile list API returns.
- **DLNA labels**
  - `ContentFeatureBuilder` builds the `protocolInfo` fourth field and the `contentFeatures.dlna.org` header: `DLNA.ORG_PN`, `DLNA.ORG_OP` (byte or time seek), `DLNA.ORG_CI` (converted or not) and `DLNA.ORG_FLAGS`.
  - `DlnaFlags` and `DlnaMaps` hold the flag bits and formatting.
  - `MediaFormatProfile` and `MediaFormatProfileResolver` map container, codec, resolution and bitrate to DLNA media format profile names such as `MP3`, `AAC_ISO_320` or `AVC_MP4_MP_HD_720p_AAC`.
  - `DlnaMimeTypes` holds DLNA-preferred MIME types (for example `audio/L16` or `video/vnd.dlna.mpeg-tts`).
- **ContentDirectory parsing**: `SearchCriteria`/`SearchType` read UPnP search strings, and `SortCriteria` reads sort strings and lists the sort capabilities.
- **Interfaces**: `IDlnaManager` (profiles and server description) and `IDeviceDiscovery` (renderer found or left). `UpnpDeviceInfo` is the discovery payload.

---

## 5. Jellyfin.Plugin.Dlna.Playback

This assembly serves the actual media bytes to DLNA devices. It's a trimmed, DLNA-specific copy of the progressive-streaming part of Jellyfin's own streaming API. It uses Jellyfin's `EncodingHelper`, `ITranscodeManager`, `StreamState` and media source manager, so ffmpeg, transcode folders and job tracking are Jellyfin's own.

- **Controllers** (`Api/`):
  - `DlnaAudioController` at `/Dlna/Audio/{itemId}/stream` and `/stream.{container}`, for GET and HEAD;
  - `DlnaVideosController` at `/Dlna/Videos/{itemId}/stream` and `/stream.{container}`, for GET and HEAD.
  They take the many query parameters that `ToDlnaUrl` writes: static flag, container, codecs, bitrates, sample rate, channels, start time, stream indexes, device profile id, play session id and so on. The classes carry no `[Authorize]` attribute, so (based on the code) any device that can reach the server's HTTP port can request a stream.
- **`StreamingHelpers.GetStreamingState`** turns a request into a `DlnaStreamState` (a subclass of Jellyfin's `StreamState`). It parses parameters, including an older positional `Params=` form, looks up the item and media source (opening a live stream if needed), applies the device profile (`ApplyDeviceProfileSettings` finds the profile by id or from the request headers), decides output container, codecs and bitrate, and chooses the transcode output path. `AddDlnaHeaders` writes `contentFeatures.dlna.org`, `transferMode.dlna.org` and the time-seek headers (`TimeSeekRange.dlna.org`), and reads the client's time-seek request.
- **`AudioHelper.GetAudioStream`** picks one of four paths:
  1. static request for an open live stream: copies it through as is;
  2. static request for a remote `http` source, such as an internet radio stream: proxies it with `FileStreamResponseHelpers.GetStaticRemoteStreamResult`;
  3. static request for a local file: serves the file, with range support (`GetStaticFileResult`), or a growing file for infinite streams;
  4. otherwise: builds an ffmpeg command line with Jellyfin's `EncodingHelper` and streams ffmpeg's growing output file (`GetTranscodedFile`). An existing job for the same output is reused. Transcoded responses send `Accept-Ranges: none`.
  `DlnaVideosController` does the same for video inline.
- **`FileStreamResponseHelpers`** holds the three response kinds above. The remote proxy forwards only a few request headers, such as `User-Agent` and `Range`.
- **`HlsCodecStringHelpers`** is a copy of core's HLS codec string helper. Nothing in the plugin calls it.
- **`Model/`**: `DlnaStreamState`, `DlnaStreamingRequestDto`, `DlnaVideoRequestDto`. **`Extensions/ClaimsPrincipalExtensions`**: reads the user id from the request, if any.

---

## 6. Rssdp

This is an adapted copy of the open-source Rssdp library (MIT, © Troy Willmot and Luke Pulverenti; see `Rssdp/LICENSE`). It knows nothing about DLNA or media. It only speaks SSDP.

- **`SsdpCommunicationsServer`** owns the UDP sockets. For each internal IPv4 address from Jellyfin's `INetworkManager`, it opens:
  - **multicast listen sockets** on port 1900, joined to `239.255.255.250`, for notifications and search requests from other devices;
  - **send sockets** on a system-chosen port, for sending searches and receiving the unicast replies. A long comment explains that Windows' own SSDP service would otherwise take those replies.
  It parses incoming datagrams with `HttpRequestParser`/`HttpResponseParser` and raises `RequestReceived`/`ResponseReceived`. It's registered once and shared (`IsShared = true`) by the publisher and the locator.
- **`SsdpDevicePublisher`** (the server side): holds the published root devices (`SsdpRootDevice`, `SsdpEmbeddedDevice`). It answers `M-SEARCH` requests whose search target matches (with a random delay, as UPnP requires), sends periodic `ssdp:alive` notifications and `ssdp:byebye` on shutdown. With Send only to matched host on, it answers from the interface on the requester's subnet and sends notifications only from each device's own address.
- **`SsdpDeviceLocator`** (the Play To side): sends `M-SEARCH` on a timer, listens for `NOTIFY` and search replies, keeps a cache of discovered devices with their cache lifetime, and raises `DeviceAvailable`/`DeviceUnavailable`.
- **The rest**: `SsdpConstants`, the device classes, the event args classes and `DisposableManagedObjectBase`.

---

## 7. Two example requests, end to end

### 7.1 A TV browses Jellyfin and plays a song

1. The TV multicasts `M-SEARCH` for `MediaServer:1`. `SsdpDevicePublisher` replies with the `LOCATION` address.
2. The TV GETs `/Dlna/{udn}/description.xml`. `DlnaManager` matches a profile from the TV's headers, and `DescriptionXmlBuilder` returns the description using that profile's identity fields.
3. The TV POSTs `Browse(ObjectID=0)` to `/Dlna/{udn}/ContentDirectory/Control`. `ContentDirectoryService` matches the profile again, picks the user and runs `ControlHandler.HandleBrowse`. It returns the user's libraries as DIDL `<container>`s.
4. The TV browses down to an album. For each track, `DidlBuilder` runs `StreamBuilder` with the profile and writes a `<res>` with a `/dlna/audio/{id}/stream.mp3?...` address and a `protocolInfo`.
5. The TV GETs that address. `DlnaAudioController` → `AudioHelper` either serves the file (static) or starts ffmpeg and streams its output, adding the DLNA headers.

### 7.2 A user casts from the Jellyfin web client to a speaker

1. `DeviceDiscovery` hears the speaker's `NOTIFY` or search reply. `PlayToManager` sees `MediaRenderer:` and creates a Jellyfin session with a `PlayToSession` controller and a `Device`. The speaker appears in the web client's cast menu.
2. The user picks the speaker and plays an album. Jellyfin calls `PlayToSession.SendPlayCommand` with the item ids.
3. `PlayToSession` builds the playlist (stream decision with the speaker's profile, stream URL, DIDL) and sends `SetAVTransportURI` and then `Play`.
4. The speaker GETs the stream URL from the plugin's `.Playback` endpoints, as in 7.1 step 5.
5. `Device` polls the speaker. `PlayToSession` reports progress to Jellyfin and announces the next track with `SetNextAVTransportURI`. When the track ends, the speaker or the plugin moves on.
6. Pause, seek and volume in the web client become SOAP calls to the speaker.

---

## 8. Things worth knowing before you change anything

- **No unit tests in the repo.** CI uses Jellyfin's shared plugin workflows (`jellyfin/jellyfin-meta-plugins`) for build, CodeQL, changelog and publishing. Style is enforced by StyleCop, Serilog and multithreading analyzers.
- **Most media decisions are Jellyfin's.** Direct play or transcode, codec choice and ffmpeg arguments come from core's `StreamBuilder` and `EncodingHelper`, steered by the device profile. A playback bug may be in core, the profile or the plugin.
- **The profile is matched again on every request.** ContentDirectory, ConnectionManager, the description and the stream endpoints each match from headers. Play To matches from the description. A device can end up with different profiles on different paths if its headers differ.
- **Profiles are read from disk only at startup.** Only the admin API updates them while the server runs.
- **No GENA notifications are sent**, and `SystemUpdateID` changes every hour rather than when the library changes. Control points that wait for change events never get them.
- **Play To learns state by polling**, about every 10 seconds, so changes made on the renderer itself show up late.
- **IPv4 only, HTTP only.**
- **Endpoints without authentication:** the `/Dlna` server endpoints use the anonymous-LAN policy, and the stream endpoints have no authorize attribute.
- **Small loose ends:** the admin profile API has no route prefix, `HlsCodecStringHelpers` is unused, `Default.xml` is only a sample, and the shipped Popcorn Hour profile has no identification.

---

## 9. Where to start reading

| If you want to... | Start at |
|---|---|
| Follow startup | `Main/DlnaHost.cs` → `DlnaServiceRegistrator.cs` |
| Understand profile loading and matching | `DlnaManager.cs`, `Jellyfin.Plugin.Dlna.Model/DlnaDeviceProfile.cs` |
| Change what devices see when browsing | `ContentDirectory/ControlHandler.cs`, `Didl/DidlBuilder.cs` |
| Change the metadata a device receives | `Didl/DidlBuilder.cs` (`WriteItemElement`, `WriteObjectClass`, `AddAudioResource`) |
| Change how casting works | `PlayTo/PlayToSession.cs`, `PlayTo/Device.cs` |
| Change how streams are served | `Jellyfin.Plugin.Dlna.Playback/AudioHelper.cs`, `StreamingHelpers.cs`, `FileStreamResponseHelpers.cs` |
| Debug discovery | `Rssdp/SsdpCommunicationsServer.cs`, `SsdpDevicePublisher.cs`, `Ssdp/DeviceDiscovery.cs` |
| Change DLNA flags or format names | `Jellyfin.Plugin.Dlna.Model/ContentFeatureBuilder.cs`, `MediaFormatProfileResolver.cs` |
