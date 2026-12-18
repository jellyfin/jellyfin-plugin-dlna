# Jellyfin DLNA plugin: device profile reference

A device profile is an XML file that tells the Jellyfin DLNA plugin how to treat one kind of DLNA device: how to recognise it, what it can play, what to convert for it, and which quirks to work around. This page describes the elements and attributes a profile can hold, what each one does in the code, and how to write a profile for a new device.

Background documents: The [overview](overview.md) explains DLNA and what profiles are for (section 6). The [architecture overview](architecture.md) explains where profiles are loaded and used.

**Based on:** jellyfin-plugin-dlna `master` at `cc2d0d6` (2026-10-17), and the profile classes in Jellyfin server 12.1 to 12.4, which are the same in all four releases. Release `v14` of the plugin reads profiles the same way, apart from the two `master`-only changes noted below. Everything here was read in the code and hasn't been tried on a running server, so read each statement as "(from the code)".

This document was written by Claude and reviewed and edited by a person.

---

## 1. Quick start

**Where profiles live.** The plugin reads two folders when the server starts.

| Kind | Folder (Debian/Ubuntu package paths) | Can be edited? |
|---|---|---|
| User profiles | `/var/lib/jellyfin/plugins/configurations/dlna/user/` | Yes. Put your own profiles here. |
| System profiles | `/var/lib/jellyfin/plugins/DLNA_<version>/profiles/` | No. These are the shipped profiles, copied out of the plugin when it starts. |

On other systems, the user folder is `<Jellyfin data folder>/plugins/configurations/dlna/user/`. Create it if it doesn't exist.

**To add or change a profile:**
1. Copy the shipped profile closest to your device from the system folder into the user folder, or start from the example in section 15 below.
2. Change its `<Name>` and edit it.
3. Restart Jellyfin. Profiles are read only at startup.
4. Check the log (see section 15.3 below) to see which profile your device was assigned.

Don't edit the system folder. Its files are only written when missing, so your edits survive a restart, but a plugin update installs into a new `DLNA_<version>` folder and they're lost.

**File name** doesn't matter to the plugin. Any `*.xml` file in either folder is read. The profile's identity is its `<Name>` element, and its id (used by the API and in stream addresses) is a hash of the file path.

---

## 2. How a profile is chosen

The plugin picks a profile separately each time a device does something, using one of two methods.

| When | What the plugin compares | Profile field used |
|---|---|---|
| A device calls Jellyfin: fetches the server description, browses, or fetches a stream (media server mode) | The HTTP request headers the device sent | `<Identification><Headers>` |
| Jellyfin finds a renderer on the network (Play To mode) | The renderer's own description XML: friendly name, manufacturer, model and so on | The other `<Identification>` fields |

**Order.** The plugin checks user profiles first, then system profiles, each group sorted by `<Name>`, and uses the first that matches. A user profile therefore always wins over a system profile that also matches.

**No match.** If nothing matches, the device gets the built-in "Generic Device" profile. That profile is written in C# (`Profiles/DefaultProfile.cs`), not read from a file. The shipped `Default.xml` is for reference only and not used, because it has no `<Identification>` and so never matches.

**Header matching** (media server mode). A profile matches if **any one** of its `<HttpHeaderInfo>` entries matches a header in the request. See section 5.2 below.

**Description matching** (Play To mode). A profile matches if **every** field it fills in matches the renderer's description. Fields left empty match anything. Each field matches if it equals the device's value (ignoring case) or if it matches the device's value as a regular expression (ignoring case, and not anchored, so it can match anywhere in the value). See section 5.1 below.

A profile with only headers never matches a Play To renderer, and a profile with only description fields never matches a device that browses Jellyfin. Many shipped profiles fill in both.

A profile with no `<Identification>` at all can never match anything. Since v14 the plugin logs a warning at startup for each one, except "Generic Device".

---

## 3. The shape of a profile file

```xml
<?xml version="1.0"?>
<Profile xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
         xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <Name>My Device</Name>

  <Identification> ... </Identification>          <!-- how to recognise the device (section 5) -->

  <!-- how Jellyfin presents itself to this device (section 4.2) -->
  <FriendlyName>Jellyfin on ${HostName}</FriendlyName>
  <Manufacturer>Jellyfin</Manufacturer>
  ...

  <!-- single-value settings (sections 4.3 to 4.6) -->
  <MaxStreamingBitrate>140000000</MaxStreamingBitrate>
  <ProtocolInfo>http-get:*:audio/mpeg:*,...</ProtocolInfo>
  ...

  <XmlRootAttributes> ... </XmlRootAttributes>    <!-- section 13 -->
  <DirectPlayProfiles> ... </DirectPlayProfiles>  <!-- section 6 -->
  <TranscodingProfiles> ... </TranscodingProfiles><!-- section 7 -->
  <ContainerProfiles> ... </ContainerProfiles>    <!-- section 8 -->
  <CodecProfiles> ... </CodecProfiles>            <!-- section 9 -->
  <ResponseProfiles> ... </ResponseProfiles>      <!-- section 12 -->
  <SubtitleProfiles> ... </SubtitleProfiles>      <!-- section 11 -->
</Profile>
```

Rules that apply everywhere:

- **Element names are case-sensitive** and must be spelled as listed here. The reader (.NET's `XmlSerializer`) **silently ignores** elements and attributes it doesn't recognize, so a misspelled name is dropped without any message.
- **Enum values** (such as `type="Audio"` or `condition="LessThanEqual"`) must be spelled as listed here. A bad value makes the whole file unreadable. The plugin then logs "Error parsing profile file" and skips the file.
- **Empty attributes** such as `audioCodec=""` are fine for text attributes. For number, true/false and enum attributes, the reader rejected empty values, but since v14 the plugin retries with empty attributes removed, and logs a warning. `master` also lowercases old `protocol="Http"`/`"HLS"` values in the same retry.
- **Lists** of containers, codecs or media types are comma-separated with no spaces: `mp3,flac,aac`. A list that starts with `-` means "everything except": `-mkv,avi`. An empty or missing list means "anything".
- **Element order** inside `<Profile>` doesn't matter to the reader. The shipped files follow the order above.
- The two `xmlns` declarations on `<Profile>` are only needed if you use `xsi:nil="true"`. They're harmless otherwise.

---

## 4. Single-value elements under `<Profile>`

### 4.1 Name and identity

| Element | Type | Default | What it does |
|---|---|---|---|
| `Name` | text | none | The profile's name. Used for sorting during matching (section 2), in log messages, and in the profile list API. Give every profile a unique name. |
| `Id` | GUID | none | Not used for profiles read from files. The plugin sets ids from the file path. Leave it out. |
| `Identification` | element | none | How to recognise the device. See section 5. |

### 4.2 How Jellyfin presents itself to the device

When a device fetches Jellyfin's server description, these values are written into it. They let a profile make Jellyfin look like the kind of server a fussy device expects. They have no effect in Play To mode, where the device never reads Jellyfin's description.

| Element | Type | What it does |
|---|---|---|
| `FriendlyName` | text | The server name shown on the device. `${HostName}` is replaced by the Jellyfin server name, keeping only letters, digits and hyphens. If missing, the server's own name is used. |
| `Manufacturer` | text | `<manufacturer>` in the description. |
| `ManufacturerUrl` | text | `<manufacturerURL>`. |
| `ModelName` | text | `<modelName>`. |
| `ModelDescription` | text | `<modelDescription>`. |
| `ModelNumber` | text | `<modelNumber>`. |
| `ModelUrl` | text | `<modelURL>`. |
| `SerialNumber` | text | `<serialNumber>`. |
| `SonyAggregationFlags` | text | If set, adds `<av:aggregationFlags xmlns:av="urn:schemas-sony-com:av">value</av:aggregationFlags>` to the description. The Sony profiles use `10`. |
| `EnableMSMediaReceiverRegistrar` | true/false | If true, lists Microsoft's MediaReceiverRegistrar service in the description. Windows Media Player and Xbox look for it. The service itself always answers, whatever this says. |

Be careful not to confuse the Elements above with the fields of the same names inside `<Identification>`, described in Section 5 below. The Elements above describe **Jellyfin as the device sees it** and the `<Identification>` fields in Section 5 below describe the **device**.

### 4.3 What the device can play

| Element | Type | Default | What it does |
|---|---|---|---|
| `SupportedMediaTypes` | list | `Audio,Photo,Video` | Play To only. Tells Jellyfin which media types the renderer accepts, so clients only offer to cast those. Values: `Audio`, `Video`, `Photo`. |
| `ProtocolInfo` | text | none | The answer to ConnectionManager's `GetProtocolInfo` action: a comma-separated list of `protocolInfo` strings such as `http-get:*:audio/mpeg:*`. Some devices read it to decide what Jellyfin can send. Most shipped profiles copy the Generic Device list. |

### 4.4 Bitrates

All values are in bits per second.

| Element | Default | Used by the plugin? |
|---|---|---|
| `MaxStreamingBitrate` | 8000000 | **Yes.** The upper limit for every stream the plugin decides, audio and video, in both modes. Above it, Jellyfin transcodes to a lower bitrate. Most shipped profiles set 140000000. |
| `MusicStreamingTranscodingBitrate` | 128000 | **Yes.** The bitrate for audio transcodes, capped at `MaxStreamingBitrate`. |
| `MaxStaticBitrate` | 8000000 | **No.** Jellyfin uses it only for "static" (download-style) requests, and the plugin always decides streams in streaming mode. |
| `MaxStaticMusicBitrate` | 8000000 | **No**, for the same reason. Shipped profiles write `xsi:nil="true"`. |

### 4.5 What goes into browse results (DIDL-Lite)

These shape the XML that describes each item when a device browses Jellyfin, and the metadata sent to a renderer in Play To.

| Element | Type | Default | What it does |
|---|---|---|---|
| `EnableAlbumArtInDidl` | true/false | false | If false, audio and video items get no image `<res>` elements (folders and photos still do). If true, they get them. `upnp:albumArtURI` is written either way. |
| `EnableSingleAlbumArtLimit` | true/false | false | If true, an item gets one image `<res>` (JPEG thumbnail, 160×160) instead of six sizes (JPEG large/medium/small/thumbnail and PNG large/thumbnail). Photos always get all six. Some devices choke on many `<res>` elements. |
| `EnableSingleSubtitleLimit` | true/false | false | If true, a video item lists at most one external subtitle. |
| `AlbumArtPn` | text | none | If set, added as `dlna:profileID` on `upnp:albumArtURI`, for example `JPEG_SM`. |
| `MaxAlbumArtWidth`, `MaxAlbumArtHeight` | number | 10000 if missing | The largest size asked for in the `upnp:albumArtURI` address. Jellyfin scales the image down to fit. |
| `MaxIconWidth`, `MaxIconHeight` | number | 48 if missing | The size asked for in the `upnp:icon` address. |
| `RequiresPlainFolders` | true/false | false | If true, every folder is a plain `object.container.storageFolder`, instead of album, artist, genre or similar classes. For devices that don't understand those classes. |
| `RequiresPlainVideoItems` | true/false | false | If true, movies and music videos are plain `object.item.videoItem`, instead of `videoItem.movie` or `videoItem.musicVideoClip`. |

Server-side folder layout (Albums, Artists, Latest and so on) isn't controlled by the profile.

### 4.6 Other

| Element | Type | What it does |
|---|---|---|
| `UserId` | GUID text | Media server mode only. Browse requests from this device see this Jellyfin user's library. If missing, empty or not an existing user, the plugin uses the Default User setting, then the first administrator, then the first user. It doesn't apply in Play To, where the user is whoever casts. The value must be a valid GUID: anything else makes browsing fail for that device. |
| `TimelineOffsetSeconds` | number | **Not used** by any code. |
| `IgnoreTranscodeByteRangeRequests` | true/false | **Not used** by any code. |

---

## 5. `<Identification>`

```xml
<Identification>
  <FriendlyName>...</FriendlyName>
  <Manufacturer>...</Manufacturer>
  <ManufacturerUrl>...</ManufacturerUrl>
  <ModelName>...</ModelName>
  <ModelNumber>...</ModelNumber>
  <ModelDescription>...</ModelDescription>
  <ModelUrl>...</ModelUrl>
  <SerialNumber>...</SerialNumber>
  <Headers>
    <HttpHeaderInfo name="User-Agent" value="SEC_" match="Substring" />
  </Headers>
</Identification>
```

### 5.1 Description fields (Play To)

The eight fields are compared with the same fields in the renderer's UPnP description XML (`<friendlyName>`, `<manufacturer>` and so on). Every field you fill in must match; empty fields are skipped.

Each field matches if:
- it equals the device's value, ignoring case; **or**
- it matches the device's value as a .NET regular expression, ignoring case.

The regular expression isn't anchored, so `Sonos` matches `Sonos, Inc.` and `samsung.com` matches `http://www.samsung.com/sec`. Characters such as `.`, `(`, `+` and `?` have regex meaning; escape them (`\.`) when you mean them literally. A broken pattern is logged as an error and treated as no match.

Use few, distinctive fields. `Manufacturer` alone is enough for many brands. Use `ModelName` or `ModelNumber` to tell a brand's models apart. `FriendlyName` is often renamed by the owner, so avoid it unless intended. `SerialNumber` is unique per unit and typically only useful for a profile meant for one physical device.

### 5.2 Headers (media server mode)

Each `<HttpHeaderInfo>` has three attributes:

| Attribute | Values | Meaning |
|---|---|---|
| `name` | header name | Which request header to look at, for example `User-Agent`, `X-AV-Client-Info`, `X-AV-Physical-Unit-Info`. Case-insensitive. |
| `value` | text | What to look for. |
| `match` | `Equals`, `Substring`, `Regex` | `Equals`: the whole header equals `value` (ignoring case). `Substring`: the header contains `value` (ignoring case). `Regex`: the header matches `value` as a regular expression (ignoring case). Default `Equals`. |

The profile matches if **any** entry matches. Entries with an empty `name`, or headers that are missing or empty in the request, don't match.

---

## 6. `<DirectPlayProfiles>`

Each `<DirectPlayProfile>` says "this device can play files of this kind as they are". If a file fits one of them, and passes the codec and container conditions (sections 8 and 9 below), and is under the bitrate limit, Jellyfin sends the original file.

```xml
<DirectPlayProfile type="Video" container="mp4,m4v" videoCodec="h264,hevc" audioCodec="aac,mp3" />
<DirectPlayProfile type="Audio" container="flac" />
<DirectPlayProfile type="Photo" container="jpeg,jpg" />
```

| Attribute | Values | Meaning |
|---|---|---|
| `type` | `Audio`, `Video`, `Photo` | Which kind of media this line is for. |
| `container` | list | File containers the device can read, as Jellyfin's media info names them (for example `mp3`, `flac`, `mp4`, `mkv`, `ts`, `avi`, `ogg`). Empty means any. |
| `audioCodec` | list | Audio codecs allowed, for `Audio` and `Video` lines (ffmpeg names: `aac`, `mp3`, `ac3`, `eac3`, `dts`, `flac`, `alac`, `opus`, `vorbis`, `wmav2`, `pcm_s16le` and so on). Empty means any. |
| `videoCodec` | list | Video codecs allowed, for `Video` lines only (`h264`, `hevc`, `mpeg2video`, `mpeg4`, `vc1`, `av1`, `vp9` and so on). Empty means any. |

A file's container can itself be a list in Jellyfin's media info (MP4 files can show as `mov,mp4,m4a,3gp,3g2,mj2`). It matches if any of its names is in the profile's list.

For audio and video, these lines are evaluated by Jellyfin's own `StreamBuilder`, the same logic Jellyfin uses for its own apps. For photos in Play To, the plugin only compares the file extension with `container`. Photos that browse results describe always get fixed image sizes and ignore these lines.

---

## 7. `<TranscodingProfiles>`

When nothing in `DirectPlayProfiles` fits, Jellyfin converts the media with ffmpeg. Each `<TranscodingProfile>` says what it may convert to. For each media type, Jellyfin uses the first line of that type it can produce, so **put the preferred output first**. For video, Jellyfin also ranks the lines by how much of the source it can copy without re-encoding.

```xml
<TranscodingProfile type="Audio" container="mp3" audioCodec="mp3" context="Streaming" />
<TranscodingProfile type="Video" container="ts" videoCodec="h264" audioCodec="aac,ac3" context="Streaming" />
<TranscodingProfile type="Photo" container="jpeg" context="Streaming" />
```

| Attribute | Values / default | Meaning |
|---|---|---|
| `type` | `Audio`, `Video`, `Photo` | The kind of media. |
| `container` | text | Output container, one value: `mp3`, `aac`, `flac`, `wav`, `ts`, `mp4`, `mkv`, `jpeg` and so on. |
| `audioCodec` | list | Output audio codec(s). For **audio** transcodes, use **one** codec; Jellyfin doesn't pick from a list there. For video, Jellyfin prefers a codec it can copy from the source. |
| `videoCodec` | list | Output video codec(s), for video. |
| `context` | `Streaming` (default), `Static` | **Must be `Streaming`** (or left out) for DLNA. The plugin always asks for streaming, so `Static` lines are never used. |
| `protocol` | `http` (default), `hls` | `http` sends one continuous stream, which is what DLNA devices expect. `hls` produces an HLS playlist address instead; few DLNA devices can play that. None of the shipped profiles use it. Lowercase only (v14 rejects `Http`/`HLS`; `master` fixes them on load). |
| `estimateContentLength` | true/false, false | If true, the plugin estimates the size of the transcoded file and gives it to the device (`size` in browse results and `Content-Length`). Some devices need a size to play or seek. |
| `transcodeSeekInfo` | `Auto` (default), `Bytes` | Audio only: controls the `DLNA.ORG_OP` seek flags of transcoded audio. With `Auto` it advertises time-based seeking only; with `Bytes` it also advertises byte-based seeking. Transcoded video is always advertised with no seek operation, whatever this says, because some players hang when told they can seek a transcode. |
| `enableMpegtsM2TsMode` | true/false, false | For `ts` output: write M2TS (192-byte packet) transport streams, which some Sony and Panasonic devices want. |
| `copyTimestamps` | true/false, false | Keep the source timestamps in the output (ffmpeg `-copyts`). Used by a few video profiles. |
| `maxAudioChannels` | number | Highest number of audio channels in the output, for example `2` to downmix. |
| `enableSubtitlesInManifest` | true/false, false | HLS only. |
| `minSegments`, `segmentLength` | number, 0 | HLS only. |
| `enableAudioVbrEncoding` | true/false, true | Jellyfin setting for variable-bitrate audio encoding. The plugin doesn't pass it on, so it has no effect here. |
| `breakOnNonKeyFrames` | — | Obsolete and ignored. The shipped files still write it. |

One limit worth knowing: when serving the stream, the plugin looks the transcoding line up again to apply `estimateContentLength`, `transcodeSeekInfo` and `copyTimestamps`. That lookup needs an exact `container` match and, for video, an exact single `videoCodec` match. A line with `videoCodec="h264,hevc"` never matches that lookup, so those three settings fall back to their defaults when the stream is served.

---

## 8. `<ContainerProfiles>`

Conditions on a whole file, by container, for video. If the file fails them, it can't be played as is.

```xml
<ContainerProfile type="Video" container="mp4,mov">
  <Conditions>
    <ProfileCondition condition="Equals" property="Has64BitOffsets" value="false" isRequired="false" />
  </Conditions>
</ContainerProfile>
```

| Attribute | Meaning |
|---|---|
| `type` | Only `Video` lines are used. Shipped profiles also have `Photo` lines (width/height limits), but nothing reads them. |
| `container` | List of containers this applies to. Empty means all. |
| `subcontainer` | Used by Jellyfin for HLS segments; not relevant for DLNA. |

The conditions use the video properties from section 10.

---

## 9. `<CodecProfiles>`

Limits on a codec: for example "this TV plays H.264 only up to level 4.1 and 1920×1080", or "this speaker plays FLAC only up to 48 kHz".

```xml
<CodecProfile type="Video" codec="h264" container="mp4,mkv">
  <Conditions>
    <ProfileCondition condition="LessThanEqual" property="Width" value="1920" isRequired="true" />
    <ProfileCondition condition="LessThanEqual" property="VideoLevel" value="41" isRequired="false" />
  </Conditions>
  <ApplyConditions />
</CodecProfile>
```

| Attribute / child | Meaning |
|---|---|
| `type` | `Video` (the video stream), `VideoAudio` (the audio stream inside a video file), `Audio` (an audio-only file). |
| `codec` | List of codecs this applies to. Empty means all codecs of that type. |
| `container` | List of containers this applies to. Empty means all. |
| `subcontainer` | HLS only; not relevant here. |
| `<Conditions>` | What the stream must satisfy. If any condition fails, the stream can't be played as is: Jellyfin re-encodes that stream, or the whole file. |
| `<ApplyConditions>` | When to use this codec profile at all. If empty, it always applies. If it has conditions, the profile applies only to streams that satisfy all of them. Example: "if the audio has more than 2 channels, then its bitrate must be at most 640 kbps". |

Codec profiles also shape transcodes. When Jellyfin converts to a codec, it applies that codec's `LessThanEqual` limits to the output (for example channels, sample rate, bitrate, width and height), so the result fits the device.

---

## 10. `<ProfileCondition>`

Used inside `<Conditions>`, `<ApplyConditions>` and `ResponseProfile` conditions.

```xml
<ProfileCondition condition="LessThanEqual" property="AudioSampleRate" value="48000" isRequired="true" />
```

| Attribute | Values | Meaning |
|---|---|---|
| `condition` | `Equals`, `NotEquals`, `LessThanEqual`, `GreaterThanEqual`, `EqualsAny` | How to compare. `EqualsAny` takes several values separated by `\|`, for example `high\|main\|baseline`. Text comparisons ignore case. |
| `property` | see table below | What to compare. |
| `value` | text | The value to compare with. Numbers use `.` as the decimal point. True/false as `true`/`false`. |
| `isRequired` | true/false | What to do when Jellyfin **doesn't know** the property for a file (for example a bitrate missing from the media info). `true`: treat as failed. `false`: treat as passed. When the value is known, `isRequired` makes no difference. |

**Properties**, grouped by where they're checked:

| Property | Value type | Checked for |
|---|---|---|
| `AudioChannels`, `AudioBitrate`, `AudioSampleRate`, `AudioBitDepth` | number | `Audio` and `VideoAudio` codec profiles |
| `AudioProfile` | text (for example `LC`, `HE-AAC`) | `VideoAudio` only |
| `IsSecondaryAudio` | true/false | `VideoAudio` only |
| `Width`, `Height` | number | video codec and container profiles; also photo response profiles |
| `VideoBitrate`, `VideoBitDepth`, `RefFrames`, `PacketLength` | number | video |
| `VideoLevel`, `VideoFramerate` | number (level as Jellyfin stores it, for example `41` for 4.1; frame rate as a decimal) | video |
| `VideoProfile` | text (for example `high`, `main`, `main 10`) | video |
| `VideoRangeType` | text (for example `SDR`, `HDR10`, `DOVI`) | video |
| `VideoCodecTag` | text (for example `avc1`, `hvc1`) | video |
| `VideoTimestamp` | `None`, `Zero`, `Valid` | video in transport streams |
| `IsAnamorphic`, `IsInterlaced`, `IsAvc`, `Has64BitOffsets` | true/false | video |
| `NumStreams`, `NumVideoStreams`, `NumAudioStreams` | number | video |
| `VideoRotation` | number | video |

A property used where it isn't checked (for example `VideoBitrate` in an `Audio` codec profile) is ignored.

---

## 11. `<SubtitleProfiles>`

Which subtitle formats the device can use, and how Jellyfin should deliver them.

```xml
<SubtitleProfile format="srt" method="External" didlMode="CaptionInfoEx" />
<SubtitleProfile format="srt" method="Embed" />
<SubtitleProfile format="pgssub" method="Encode" />
```

| Attribute | Values | Meaning |
|---|---|---|
| `format` | `srt`, `subrip`, `ass`, `ssa`, `vtt`, `sub`, `smi`, `pgssub`, `dvdsub`, `dvbsub` and so on | The subtitle format, as Jellyfin names it. |
| `method` | `External`, `Embed`, `Encode`, `Drop`, `Hls` | `External`: a separate subtitle file, listed in the browse result. `Embed`: the subtitles stay inside the video container. `Encode`: burnt into the picture (forces a video transcode). `Drop`: removed. `Hls`: HLS only. |
| `didlMode` | empty, `CaptionInfoEx`, `smi` | For `External` only: how the subtitle address is written in the browse result. Empty: an extra `<res protocolInfo="http-get:*:text/<format>:*">`. `CaptionInfoEx`: a Samsung-style `<sec:CaptionInfoEx sec:type="<format>">` element (needs the `xmlns:sec` root attribute, section 13). `smi`: `<res protocolInfo="http-get:*:smi/caption:*">`. |
| `language` | list | Limit the line to these subtitle languages. Empty means all. |
| `container` | list | Limit the line to these output containers. Empty means all. |

Jellyfin picks the subtitle method with the same `StreamBuilder` logic it uses for its own apps. Which subtitle track is shown is chosen on the server; few DLNA devices let the user pick one.

---

## 12. `<ResponseProfiles>`

Overrides for what the plugin **tells** the device about a stream: its MIME type and DLNA format name (`DLNA.ORG_PN`). They don't change the stream itself, only its labels. Use them when a device refuses a stream because of how it's labelled.

```xml
<ResponseProfile type="Video" container="ts" videoCodec="h264" audioCodec="aac" orgPn="AVC_TS_HD_24_AC3_T,AVC_TS_HD_50_AC3_T" mimeType="video/vnd.dlna.mpeg-tts">
  <Conditions />
</ResponseProfile>
<ResponseProfile type="Audio" container="m4a" audioCodec="aac" mimeType="audio/mp4" />
```

| Attribute / child | Meaning |
|---|---|
| `type` | `Audio`, `Video`, `Photo`. |
| `container`, `audioCodec`, `videoCodec` | Which outputs this applies to (lists; empty means any). |
| `mimeType` | MIME type to use in the browse result's `protocolInfo` and in the stream's `Content-Type`. |
| `orgPn` | DLNA format name(s) to advertise. For video, each name in the list produces its own `<res>` entry. If empty, the plugin works one out itself. |
| `<Conditions>` | Extra conditions on the output (same properties as section 10). |

The first matching line is used.

---

## 13. `<XmlRootAttributes>`

Extra attributes added to the root element of the server description and of every DIDL-Lite browse result. Devices from some makers look for their own namespace there before using their extensions.

```xml
<XmlRootAttributes>
  <XmlAttribute name="xmlns:sec" value="http://www.sec.co.kr/" />
</XmlRootAttributes>
```

Shipped profiles use `xmlns:av` (Sony), `xmlns:sec` (Samsung) and `xmlns:pv` (Panasonic). Declaring `xmlns:sec` also switches on Samsung resume bookmarks (`sec:dcmInfo`) in browse results.

---

## 14. How the parts work together

For each audio or video item, the plugin hands the profile to Jellyfin's `StreamBuilder`, which decides how to send it, roughly in this order:

1. **Direct play:** a `DirectPlayProfile` matches the file's container and codecs, the codec and container profiles pass, and the bitrate is within `MaxStreamingBitrate`. The original file is sent as is.
2. **Direct stream (remux):** the codecs are fine but the container isn't. Jellyfin repackages the streams into a transcoding container without re-encoding. If the device can't take the source container, the plugin forces a full transcode decision instead of sending the original file.
3. **Transcode:** otherwise, Jellyfin converts with ffmpeg to the first suitable `TranscodingProfile`, copying any stream that already fits and applying the codec limits to the rest.

The result then picks up its labels: `ResponseProfiles` (or the plugin's own rules) for the MIME type and `DLNA.ORG_PN`, `transcodeSeekInfo` and `estimateContentLength` for the seek flags and size. Subtitles follow `SubtitleProfiles`.

In media server mode this decision is made while building browse results, and written into the stream address. In Play To it's made when an item is sent to the renderer.

---

## 15. Writing a profile for a new device

### 15.1 Find out what identifies the device

- **For a device that browses Jellyfin** (TV, receiver, app): you need its request headers. Turn on debug logging for the plugin (see the overview, section 4). An unknown device logs `No matching device profile found.` with its headers. `User-Agent` is the usual choice; some devices send their own headers such as `X-AV-Client-Info`.
- **For a renderer you cast to** (Play To): you need its description XML. Its address is in the `LOCATION` of its SSDP announcement. A UPnP browser tool shows it, or the log line `No matching device profile found. The default will need to be used.` (information level) prints the fields. In most cases `<manufacturer>` and `<modelName>` are used.

### 15.2 Find out what the device can play

Use the maker's specifications, and test with files you know. Start narrow (only formats you've confirmed) and widen. A too-generous `DirectPlayProfile` gives you files the device can't play; a too-narrow one only costs some transcoding.

### 15.3 Minimal example

A renderer that plays MP3, AAC and FLAC up to 48 kHz stereo, and gets everything else as FLAC:

```xml
<?xml version="1.0"?>
<Profile>
  <Name>Example Speaker</Name>

  <Identification>
    <Manufacturer>Example Audio</Manufacturer>
    <ModelName>Speaker 2</ModelName>
    <Headers>
      <HttpHeaderInfo name="User-Agent" value="ExampleSpeaker" match="Substring" />
    </Headers>
  </Identification>

  <SupportedMediaTypes>Audio</SupportedMediaTypes>
  <MaxStreamingBitrate>40000000</MaxStreamingBitrate>
  <MusicStreamingTranscodingBitrate>320000</MusicStreamingTranscodingBitrate>
  <EnableSingleAlbumArtLimit>true</EnableSingleAlbumArtLimit>
  <MaxAlbumArtWidth>600</MaxAlbumArtWidth>
  <MaxAlbumArtHeight>600</MaxAlbumArtHeight>
  <ProtocolInfo>http-get:*:audio/mpeg:*,http-get:*:audio/mp4:*,http-get:*:audio/flac:*</ProtocolInfo>

  <DirectPlayProfiles>
    <DirectPlayProfile type="Audio" container="mp3" />
    <DirectPlayProfile type="Audio" container="m4a,mp4,aac" audioCodec="aac" />
    <DirectPlayProfile type="Audio" container="flac" />
  </DirectPlayProfiles>

  <TranscodingProfiles>
    <TranscodingProfile type="Audio" container="flac" audioCodec="flac" />
  </TranscodingProfiles>

  <CodecProfiles>
    <CodecProfile type="Audio">
      <Conditions>
        <ProfileCondition condition="LessThanEqual" property="AudioSampleRate" value="48000" isRequired="false" />
        <ProfileCondition condition="LessThanEqual" property="AudioChannels" value="2" isRequired="true" />
      </Conditions>
      <ApplyConditions />
    </CodecProfile>
  </CodecProfiles>
</Profile>
```

Save it in the user folder, restart Jellyfin, and for Play To look in the log for `DLNA Session created for <device> using profile Example Speaker` or for media server mode look for `Found matching device profile: Example Speaker` (debug level).

### 15.4 Checking the result

- In Play To, the renderer appears as a Jellyfin session, and the dashboard's list of active devices shows whether it plays directly or transcodes. Media server mode creates no session, so check the log and the stream address instead: `Static=true` in the address means the original file.
- Transcodes leave an ffmpeg log in Jellyfin's log folder, with the reason.
- If the device shows "unsupported format", compare its `protocolInfo` in the browse result with what it expects, and try a `ResponseProfile`.

---

## 16. Gotchas

- **Profiles load once.** Edit, then restart Jellyfin.
- **Misspelled elements are ignored silently.** Check spelling and case against the description above if a setting seems to have no effect.
- **A bad enum value drops the whole file**, with an "Error parsing profile file" error in the log.
- **Regex characters in identification fields.** `.` in `samsung.com` matches any character. Usually harmless, but `(` or `+` can break the pattern.
- **Headers and description fields are separate.** A media-server-only device needs `<Headers>`; a Play To renderer needs the description fields.
- **User profiles always win**, so a broad user profile (for example `Manufacturer` = `.*`) catches every renderer.
- **`context="Static"` transcoding lines are never used.**
- **`MaxStaticBitrate`, `MaxStaticMusicBitrate`, `TimelineOffsetSeconds`, `IgnoreTranscodeByteRangeRequests`, Photo `ContainerProfiles`, `enableAudioVbrEncoding` and `breakOnNonKeyFrames` have no effect** in the current code.
- **Same profile for different paths.** Browsing, streaming and the server description each match the profile from the request headers. If a device sends different headers on different requests (some do), it can end up with different profiles.
- **`UserId` must be a valid GUID** or browsing fails for that device.
- **No schema.** There's no XSD (yet) to validate against; this page is the reference.

---

## 17. Shipped profiles

`master` ships 32 profiles (30 in v14; WiiM and Yamaha MusicCast were added after it). The table shows how each one is matched.

| Profile | Matched by |
|---|---|
| Denon AVR, Linksys DMA2100, Sonos | Description fields only, so Play To only |
| All the others (27 on `master`) | Both headers and description fields |
| Default ("Generic Device"), Popcorn Hour | Nothing: no `<Identification>`, so never matched |

Most description matches use one or two fields: `Manufacturer` (Sonos, Marantz, WiiM, Sharp), `FriendlyName` (LG, PlayStation, foobar2000), `ModelName` (Xbox One, WDTV, Linksys) or `ModelNumber` (Sony Blu-ray 2013–2016). Most header matches use `User-Agent`; the Sony profiles use `X-AV-Client-Info` or `X-AV-Physical-Unit-Info` with regular expressions, and Xbox One also uses `FriendlyName.DLNA.ORG`.
