# Jellyfin DLNA plugin: an overview

This document explains what DLNA is, what the Jellyfin DLNA plugin does and doesn't do, how it fits into Jellyfin, how it is used, and the part that device profiles play. Other documents cover the architecture, device profile files element by element, and troubleshooting.

**Based on:** jellyfin-plugin-dlna `master` at `cc2d0d6` (2026-10-17) and release `v14` (`21cd9fc`), which targets Jellyfin 12.1 and later (`targetAbi 12.1.0.0`, .NET 10). Statements marked **(from the code)** were read in the source and haven't been checked on a running server. Everything else is either general DLNA background or was seen on a running server.

This document was written by Claude and reviewed and edited by a person.

---

## 1. What DLNA is

**DLNA** (Digital Living Network Alliance) was an industry group, started in 2003, that wrote guidelines so that TVs, game consoles, AV receivers, network speakers and media servers from different makers could share media on a home network without setup. The group wound up in 2017, but its guidelines remain built into millions of devices, and "DLNA" is still the common name for this kind of home media sharing.

DLNA isn't a protocol of its own. It is a set of rules layered on **UPnP AV** (Universal Plug and Play, Audio/Video), which defines the devices and services. DLNA adds a list of required media formats and some extra labels.

### The roles

UPnP AV splits the job into three roles:

| Role | Short name | What it does | Examples |
|---|---|---|---|
| Media Server | DMS | Holds media and offers it as a browsable catalogue | Jellyfin with the DLNA plugin, NAS boxes, Plex, MiniDLNA |
| Media Renderer | DMR | Plays a stream it is told to play | Smart TVs, Sonos, AV receivers, WiiM, game consoles |
| Control Point | DMC | Browses a server and tells a renderer what to play | A phone app such as BubbleUPnP, the TV's own menu, or Jellyfin with this plugin when it casts (Play To) |

A single box often fills more than one role. A smart TV is usually a renderer plus a control point: you browse a server from the TV's menu and it plays what you pick.

### How it works, at a high level

1. **Discovery (SSDP).** Devices find each other with the Simple Service Discovery Protocol: small HTTP-style messages sent by UDP multicast to `239.255.255.250` on **port 1900**. A device announces itself with `NOTIFY ... ssdp:alive` messages and answers searches (`M-SEARCH`). Each announcement carries a `LOCATION` web address.
2. **Description.** The `LOCATION` address returns a device description XML. It gives the device's friendly name, manufacturer, model name and number, serial number and the services it offers, with their control addresses.
3. **Control (SOAP).** Control points call actions on those services by sending SOAP (XML over HTTP) requests. The main services are:
   - **ContentDirectory** (on a server): `Browse` and `Search` the catalogue.
   - **ConnectionManager** (on both): lists the formats a device can send or receive (`GetProtocolInfo`).
   - **AVTransport** (on a renderer): `SetAVTransportURI`, `Play`, `Pause`, `Stop`, `Seek`, `GetTransportInfo`, `GetPositionInfo`.
   - **RenderingControl** (on a renderer): volume and mute.
4. **Metadata (DIDL-Lite).** Catalogue entries and "now playing" details travel as DIDL-Lite, an XML format. Each item has a title, a class (such as `object.item.audioItem.musicTrack`), artist, album art, and one or more `<res>` elements. A `<res>` gives a stream address plus a **protocolInfo** string saying how it can be fetched and what it is, for example `http-get:*:audio/mpeg:DLNA.ORG_PN=MP3;DLNA.ORG_OP=01;DLNA.ORG_FLAGS=...`.
5. **Streaming (plain HTTP).** The renderer fetches the stream address with ordinary HTTP GET requests, often with `Range` headers for seeking. DLNA adds headers such as `transferMode.dlna.org` and `TimeSeekRange.dlna.org`.
6. **Eventing (GENA).** Devices can subscribe to another device's state changes with `SUBSCRIBE`/`NOTIFY` messages.

### What DLNA can't do

- **Local network only.** SSDP multicast doesn't cross routers, so devices must be on the same subnet. There's no remote use.
- **No logins.** Any device on the network can browse a server. Servers decide for themselves what to show.
- **No HTTPS.** Streams and control messages are plain HTTP.
- **Devices differ a lot.** Each renderer plays its own set of formats and reads the standard in its own way, which is why servers keep per-device profiles (section 6).

---

## 2. What the plugin does

Since Jellyfin 10.9, DLNA isn't part of the core server. It's a first-party plugin that you install from the plugin catalogue (Dashboard > Plugins > Catalog > DLNA) and enable with a server restart. Once installed, it does four jobs.

### 2.1 Jellyfin as a DLNA Media Server (DMS)

The plugin announces the Jellyfin server on the network as a `urn:schemas-upnp-org:device:MediaServer:1` named after the server. It serves a device description and these services:

- **ContentDirectory:** `Browse`, `Search`, `GetSearchCapabilities`, `GetSortCapabilities`, `GetSystemUpdateID`, `X_GetFeatureList`/`GetFeatureList`, `X_BrowseByLetter` and `X_SetBookmark`, which saves the resume position for some Samsung TVs **(from the code)**.
- **ConnectionManager**
- **X_MS_MediaReceiverRegistrar:** a Microsoft service that Windows Media Player and Xbox look for before they treat a server as a media source.

TVs, consoles, speakers and control-point apps can then browse the Jellyfin library and play from it. The tree follows Jellyfin's library views. Music libraries get sub-folders such as Latest, Playlists, Albums, Album Artists, Artists, Songs, Genres and Favourites, and movie and TV libraries get their own. Continue Watching, Next Up and Live TV channels are included too **(from the code)**.

**Which user's library?** DLNA has no logins, so the plugin browses as one Jellyfin user, chosen in this order **(from the code)**:
1. the `UserId` set in the matched device profile, if any;
2. the plugin's **Default User** setting;
3. the first administrator account;
4. the first user.

Every device that matches no profile with a `UserId` sees the same user's library. Anyone on the local network can browse it. The DLNA endpoints use Jellyfin's anonymous-LAN access policy.

### 2.2 Play To: Jellyfin controls DLNA renderers

When **Enable Play To** is on, the plugin searches the network for `MediaRenderer` devices. For each one it finds, it creates a Jellyfin **session**, which is the same kind of object a logged-in Jellyfin app creates. The renderer then shows up as a cast target in Jellyfin's web client and apps (the cast icon), labelled with the device's friendly name.

In DLNA terms, the plugin is then both the **control point** and the **media server**. It tells the renderer what to play and serves the stream the renderer fetches. The Jellyfin web client or app you cast from isn't part of the DLNA exchange. It's a remote control for the Jellyfin server, which passes your commands on to the renderer.

When you send something to it, the plugin:
1. works out which stream suits the renderer, using the device profile and Jellyfin's stream builder (section 5);
2. sends `SetAVTransportURI` with a DIDL-Lite description and then `Play`;
3. polls the renderer about every 10 seconds while it plays (`GetTransportInfo`, `GetPositionInfo`) and reports position and state back to Jellyfin, so progress, "now playing" and resume points work **(from the code)**.

From a Jellyfin client you can then use stop, pause, resume, play/pause, seek, next and previous track, volume up/down/set, mute/unmute, and audio and subtitle track changes **(from the code)**. Queues are kept on the Jellyfin side, which sends one item at a time.

### 2.3 Serving and converting the streams

The plugin has its own stream endpoints, `/Dlna/Audio/{itemId}/stream` and `/Dlna/Videos/{itemId}/stream` (with optional `.{container}` suffixes), in a separate assembly, `Jellyfin.Plugin.Dlna.Playback`. Depending on the device profile, a stream is either:
- **direct played**: the file or remote stream is passed through as is, with HTTP range support; or
- **transcoded**: Jellyfin's ffmpeg converts it to a container and codec the renderer accepts. The plugin uses Jellyfin's media encoder and doesn't include ffmpeg itself.

Both kinds of request add the DLNA headers that renderers expect, such as `contentFeatures.dlna.org` and `transferMode.dlna.org`.

### 2.4 Device profiles

The plugin keeps a set of device profiles, XML files that describe what each family of devices can play and what quirks it has. Section 6 introduces them, and a separate reference will cover them in full.

---

## 3. What the plugin doesn't do

- **It isn't a renderer.** Jellyfin can't be the target of a DLNA cast from another app.
- **It has no control point screen of its own.** You control renderers from the cast menu in Jellyfin's clients, not from a page in the plugin.
- **No access from outside the network**, by design.
- **No IPv6.** It only announces itself on IPv4 interfaces that support multicast **(from the code)**.
- **No HTTPS-only servers.** If Jellyfin is set to require HTTPS, the plugin logs "The DLNA specification does not support HTTPS." and doesn't start **(from the code)**.
- **No per-device logins.** Devices browse as one user (section 2.1).
- **No profile editor in the web dashboard.** The editor that existed before 10.9 wasn't carried over. Profiles are edited as files, or through the admin-only REST endpoints in section 6.
- **It doesn't cast to Chromecast or AirPlay.** Those are different protocols that the plugin doesn't handle. Some speakers support both AirPlay and DLNA.
- **No vendor-specific music services.** For example, it doesn't add Jellyfin to Sonos as a Sonos music service. It works with Sonos through Sonos's DLNA renderer only.
- **No song changes partway through a stream.** For a live stream, the renderer gets one title when playback starts. Nothing updates the artist or song while it plays.

---

## 4. How the plugin fits into Jellyfin

### Code layout

| Project | Purpose |
|---|---|
| `src/Jellyfin.Plugin.Dlna` | The plugin itself: startup, SSDP announce and discovery, the server services (ContentDirectory, ConnectionManager, MediaReceiverRegistrar, eventing), Play To, the profile manager, the settings page, the admin API, translations, icons, and the device profile XML files (embedded resources). |
| `src/Jellyfin.Plugin.Dlna.Model` | Profile and DLNA data classes: `DlnaDeviceProfile`, `DeviceIdentification`, `HttpHeaderInfo`, `ResponseProfile`, DLNA flag and protocolInfo builders. |
| `src/Jellyfin.Plugin.Dlna.Playback` | The `/Dlna/Audio` and `/Dlna/Videos` stream endpoints and their direct-play and transcode helpers. |
| `src/Rssdp` | A copy of the open-source Rssdp SSDP library, adapted for Jellyfin, under its own licence file. |

### Startup

`DlnaHost` is an ASP.NET `IHostedService` that Jellyfin starts with the server. On start it **(from the code)**:
1. stops if Jellyfin requires HTTPS;
2. writes the built-in profiles to disk and loads the system and user profiles (section 6);
3. starts device discovery (SSDP search and listening);
4. starts the SSDP publisher, which announces the MediaServer on every LAN IPv4 interface with a description address of `http://<interface address>:<http port><base URL>/dlna/<server uuid>/description.xml`;
5. starts the Play To manager if Play To is on.

When the plugin's settings are saved, it reloads discovery, the publisher and Play To without a restart **(from the code)**.

### Jellyfin services it relies on

The plugin uses Jellyfin's own services for everything that isn't DLNA. These include the library manager (items and views), user manager (which user browses), user data manager (played state and resume positions), session manager (Play To devices appear as sessions), media source manager and media encoder (streams and ffmpeg), image processor (album art and posters), network manager (which interfaces and addresses to use) and the server's HTTP host (all DLNA web addresses are served by Jellyfin's web server on its HTTP port). It also uses Jellyfin's `StreamBuilder` and its `DeviceProfile` classes from `MediaBrowser.Model.Dlna`, which Jellyfin's own apps use too.

### Ports and network

- **UDP 1900** for SSDP. It can't be changed, because UPnP fixes it.
- **Jellyfin's HTTP port** (8096 by default) for description, control and streams. HTTPS isn't used.
- **Docker:** use host networking, or multicast won't reach the container.
- **Base URL:** the Jellyfin docs warn that setting a Base URL is known to break the DLNA plugin. The plugin does put the base URL into its description address **(from the code)**, but devices vary.

### Settings (Dashboard > Plugins > DLNA)

| Setting | Default | What it does |
|---|---|---|
| Enable Play To | on | Look for renderers and offer them as cast targets in Jellyfin clients. |
| Client Discovery Interval | 60 s | How often to send an SSDP search for renderers. |
| Blast Alive Messages | on | Send regular `ssdp:alive` announcements for the server. |
| Alive Message Interval | 180 s | How often to send them. The Jellyfin docs say 30 s helps some devices find the server. |
| Send only to matched host | on | Send search replies and announcements only on the interface that matches the requester's network **(from the code)**. |
| Default User | none (first admin) | The Jellyfin user whose library DLNA devices browse. |

The settings are stored in `plugins/configurations/Jellyfin.Plugin.Dlna.xml` under Jellyfin's data folder. The settings page's Help button opens the GitHub repo.

### Logging

To see DLNA debug logs, add `"Jellyfin.Plugin.Dlna": "Debug"` under `Serilog > MinimumLevel > Override` in `logging.default.json` (the Jellyfin docs show the full block). When the server can't find a profile for a device, the log line includes the device's details, which is the starting point for writing a profile.

---

## 5. Ways to use it

1. **Browse from the device.** A TV, console, AV receiver or DLNA app finds "Jellyfin" in its media sources and browses the library. This is the most common use. The device decides what to play, and the server checks the device profile to decide whether to send the original file or a converted stream.
2. **Push from Jellyfin (Play To).** In the Jellyfin web client or an app, you pick a DLNA renderer from the cast menu and play to it. Jellyfin stays in control, and progress, played state and resume work as for any Jellyfin client. This is how most people use network speakers such as Sonos or WiiM with Jellyfin.
3. **A third-party control point.** An app such as BubbleUPnP browses Jellyfin (as a server) and tells a renderer to play. Jellyfin only serves the content, and the app controls playback.
4. **Through other plugins' content.** Anything that shows up in a user's Jellyfin library can reach DLNA devices: Live TV channels, plugin channels and so on. How well it works depends on whether the device accepts the stream type. Live and endless streams are the hardest case.

---

## 6. Device profiles: what they are for

Renderers differ in what they can play (containers, codecs, bitrates, resolutions, subtitles) and in their quirks. A **device profile** is an XML file that records this for one kind of device. The plugin uses it to decide:

- **Who the device is (identification).** This matches a profile to a device.
- **Whether to direct play or transcode,** and if transcoding, into what (direct play, container, codec and transcoding profiles).
- **Limits**, such as maximum streaming bitrate, maximum music transcoding bitrate and album art size.
- **How to label things** in DIDL-Lite and HTTP headers: MIME types, DLNA profile names (`orgPn`), extra XML attributes, Sony aggregation flags, the protocolInfo list it advertises, and which subtitle methods it supports.
- **Behaviour switches**, such as plain folders, plain video items, whether album art goes in the DIDL, and which user to browse as.

A shortened example (the shipped Sonos profile):

```xml
<Profile>
  <Name>Sonos</Name>
  <Identification>
    <Manufacturer>Sonos, Inc.</Manufacturer>
  </Identification>
  <MusicStreamingTranscodingBitrate>355000</MusicStreamingTranscodingBitrate>
  <DirectPlayProfiles>
    <DirectPlayProfile type="Audio" container="mp3"/>
    <DirectPlayProfile type="Audio" container="flac"/>
    <!-- ... more containers ... -->
  </DirectPlayProfiles>
  <TranscodingProfiles>
    <TranscodingProfile type="Audio" container="flac" audioCodec="flac" context="Streaming"/>
  </TranscodingProfiles>
  <CodecProfiles>
    <CodecProfile type="Audio" container="mp3">
      <Conditions>
        <ProfileCondition condition="LessThanEqual" property="AudioSampleRate" value="48000" isRequired="true"/>
      </Conditions>
    </CodecProfile>
  </CodecProfiles>
</Profile>
```

### How a profile is matched **(from the code)**

There are two cases, because the plugin meets devices in two ways:

- **Play To** (Jellyfin talks to a renderer). The plugin reads the renderer's description XML and compares its FriendlyName, Manufacturer, ManufacturerUrl, ModelName, ModelNumber, ModelDescription, ModelUrl and SerialNumber with the profile's `<Identification>` fields. Every field the profile fills in must match. An empty field matches anything. A match can be an exact, case-insensitive equal or a case-insensitive regular expression. The regular expression isn't anchored, so `Sonos` matches `Sonos, Inc.`.
- **Server** (a device browses Jellyfin or fetches a stream). The plugin compares the incoming HTTP headers with the profile's `<Identification><Headers>` entries, each with a match type of `Equals`, `Substring` or `Regex`. Any one header that matches is enough. For example, the Xbox One profile looks for `User-Agent` containing `NSPlayer/12`.

Profiles are tried with **user profiles first, then system profiles, each in name order**, and the **first match wins**. If nothing matches, the plugin uses a **built-in generic profile** ("Generic Device") defined in code.

### Where the files live

| Kind | Location (Linux package install) | Notes |
|---|---|---|
| System (shipped) profiles | `/var/lib/jellyfin/plugins/DLNA_<version>/profiles/` | Written from the plugin's embedded copies at startup, but only where a file is missing. A new plugin version gets a new folder, so edits here are lost on upgrade. |
| User (custom) profiles | `/var/lib/jellyfin/plugins/configurations/dlna/user/` | Created at startup if missing. User profiles are checked before system profiles, so this is where an override goes. |

On other installs, both sit under Jellyfin's data folder in the same relative places.

Things worth knowing **(from the code)**:
- Profiles are read **once at startup**. A file you add or change by hand takes effect after a restart.
- To **override** a shipped profile, copy it into the user folder and edit it, ideally under a new `<Name>`. Because user profiles are checked first, your copy wins when its identification matches.
- **`Default.xml` is only a sample.** It is loaded as "Generic Device" but has no identification, so it never matches. The fallback for unmatched devices is the built-in profile in code, so editing `Default.xml` changes nothing.
- A profile with **no `<Identification>`** can never match. That is true of the shipped Popcorn Hour profile. v14 logs a warning at startup for each such profile.
- v14 can read older 10.8-era custom profiles that have empty attributes. Master also accepts their `Http`/`HLS` protocol values spelled with capitals.
- There's an **admin-only REST API** for profiles: list, get, get default, create, update and delete. The controller has no route prefix, so from the code the paths are `/ProfileInfos`, `/Profiles/Default`, `/Profiles/{id}` and `/Profiles`. This hasn't been checked on a server. Profiles created or updated through it go to the user folder and take effect without a restart.

### Shipped profiles (v14 and master)

Default (Generic Device), Denon AVR, DirecTV HD-DVR, Dish Hopper-Joey, foobar2000, LG Smart TV, Linksys DMA2100, Marantz, MediaMonkey, Panasonic Viera, Popcorn Hour, Samsung Smart TV, Sharp Smart TV, Sonos, Sony Blu-ray Player (2013-2016 and generic), Sony Bravia (2010-2014), Sony PlayStation 3, PS3 (Movian), PlayStation 4, WDTV Live, Windows Media Player, Xbox One. Master also adds WiiM and Yamaha MusicCast. That makes 30 files on v14 and 32 on master.

The profile files use about 50 elements and 27 attributes. None of them is explained in the repo yet. The core classes in Jellyfin's `MediaBrowser.Model/Dlna` (`DeviceProfile`, `DirectPlayProfile`, `TranscodingProfile`, `CodecProfile`, `ContainerProfile`, `ProfileCondition`, `SubtitleProfile`) have short code comments.

---

## 7. Glossary

| Term | Meaning |
|---|---|
| UPnP AV | The device and service definitions that DLNA is built on. |
| SSDP | Discovery by UDP multicast on port 1900 (`NOTIFY`, `M-SEARCH`). |
| DMS / DMR / DMC | Media Server / Media Renderer / Media Controller (control point). |
| Description XML | A device's self-description, found at the SSDP `LOCATION` address. |
| SOAP | XML requests used to call a service's actions. |
| ContentDirectory | The server service for browsing and searching the catalogue. |
| AVTransport | The renderer service for play, pause, stop, seek and setting the stream address. |
| RenderingControl | The renderer service for volume and mute. |
| ConnectionManager | Lists the formats (protocolInfo) a device sends or accepts. |
| DIDL-Lite | The XML format for catalogue entries and track metadata. |
| `<res>` / protocolInfo | A stream address and its `protocol:network:mime:extra` description. |
| DLNA.ORG_PN | A DLNA media format profile name, such as `MP3` or `AVC_MP4_MP_SD`. |
| DLNA.ORG_OP / FLAGS | Seek support (byte range or time) and transfer flags (streaming, interactive, background). |
| GENA | UPnP eventing (`SUBSCRIBE`/`NOTIFY`). |
| Play To | The plugin's name for Jellyfin controlling a DLNA renderer. |
| Device profile | An XML file that tells the plugin what one kind of device can play and how to talk to it. |
| System / user profile | A profile shipped with the plugin / one added by the server admin. |

---

## 8. Where to read next

- Jellyfin docs, DLNA page: setup, ports, Docker, troubleshooting tips and logging (`docs/general/post-install/networking/3_dlna.md` in the jellyfin.org repo).
- The plugin source: `src/Jellyfin.Plugin.Dlna/DlnaManager.cs` (profile loading and matching), `Main/DlnaHost.cs` (startup), `PlayTo/` (Play To), `ContentDirectory/` (browsing), `Didl/` (metadata) and `Profiles/Xml/` (the shipped profiles).
- Companion documents: [architecture.md](architecture.md) (how the code is organised), [device-profile-reference.md](device-profile-reference.md) (every profile element and attribute) and [troubleshooting.md](troubleshooting.md) (problems by symptom).
