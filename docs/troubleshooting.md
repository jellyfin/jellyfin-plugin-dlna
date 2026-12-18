# Jellyfin DLNA plugin: troubleshooting guide

This guide helps you work out why a DLNA device can't find, browse or play from Jellyfin, or why casting to a renderer misbehaves. It's organised by symptom. Each section says what to check, what the log shows, and what you can change.

The [overview](overview.md) explains the terms used here (media server mode, Play To, SSDP, renderer). The [device profile reference](device-profile-reference.md) explains profiles in detail.

**Based on:** jellyfin-plugin-dlna `master` at `cc2d0d6` (2026-10-17) and v14, on Jellyfin 12.1 to 12.4. Log messages are quoted from the code. The causes and fixes come from reading the code and haven't all been tried on a running server.

This document was written by Claude and reviewed and edited by a person.

---

## 1. Before you start

### 1.1 Turn on debug logging for the plugin

Most useful messages are at debug level. Add the plugin to `logging.default.json` in Jellyfin's config folder (`/etc/jellyfin/` on Debian/Ubuntu packages), then restart Jellyfin:

```json
{
  "Serilog": {
    "MinimumLevel": {
      "Default": "Information",
      "Override": {
        "Microsoft": "Warning",
        "System": "Warning",
        "Jellyfin.Plugin.Dlna": "Debug",
        "Rssdp": "Debug"
      }
    }
  }
}
```

`Rssdp` covers the discovery code, which logs under its own name. Turn both back to `Information` afterwards because debug logging is verbose.

Logs are in Jellyfin's log folder (`/var/log/jellyfin/` on Debian/Ubuntu) and in Dashboard > Logs.

### 1.2 What a healthy start looks like

After a restart you should see, at information level:

- `Using system profile directory ...` and `Using user profile directory ...`
- `Registering publisher for urn:schemas-upnp-org:device:MediaServer:1 on <IP address> with uri http://<IP>:8096/dlna/<id>/description.xml`, once for each network interface the server announces on.

Check that the IP addresses are the ones your devices can reach. If the line is missing, or shows the wrong address, start at section 2.

### 1.3 Quick checklist

| Check | Why |
|---|---|
| DLNA plugin installed and Jellyfin restarted | Since Jellyfin 10.9, DLNA is a plugin, not built in. |
| Server and device on the **same subnet** | Discovery uses multicast, which doesn't cross routers. |
| Docker uses **host networking** | Multicast doesn't reach a bridged container. |
| Firewall allows **UDP 1900** and the **HTTP port** (8096 by default) from the LAN | 1900 is discovery; devices then fetch everything over HTTP. |
| **No Base URL** set (Dashboard > Networking) | Known to break DLNA. |
| Jellyfin **not set to require HTTPS** | DLNA is HTTP only; the plugin won't start. |
| Jellyfin's **LAN networks** setting includes the device's address | Jellyfin's DLNA endpoints only answer devices Jellyfin considers local. |

---

## 2. The server doesn't show up on my device

Your TV, receiver or app lists DLNA servers, but Jellyfin isn't among them.

**Check the start-up log** (section 1.2).

| Log message | Meaning | What to do |
|---|---|---|
| `The DLNA specification does not support HTTPS.` | Jellyfin listens on HTTPS and requires it. The plugin stops at start-up. | Untick "Require HTTPS" in Dashboard > Networking, or serve DLNA from a server that allows HTTP. |
| `Failed to bind to multicast address: ... DLNA will be unavailable` | Another program holds UDP port 1900 in a way Jellyfin can't share, or the system refused multicast. | Find what uses port 1900 (`sudo ss -ulpn 'sport = :1900'`). Common culprits: another media server, minidlna, a UPnP proxy. |
| `Failed to create SSDP UDP multicast socket for ... on interface ...` | One interface couldn't join the multicast group. | Check that interface is up and supports multicast, and check that other interfaces still work. |
| `Not answering searches sent directly to <IP>: could not bind port 1900 (...)` | A warning. Only devices that search by sending straight to Jellyfin's address are affected; normal multicast discovery still works. Common on Windows, whose own SSDP service holds the port. | Usually nothing. |
| `Found no usable IPv4 interface, not registering any server endpoint` | Jellyfin's network settings provide no IPv4, multicast-capable LAN interface. | Check Dashboard > Networking: LAN networks, bind addresses, and "Enable IPv4". |
| No `Registering publisher ...` line, or the wrong IP | The plugin announces on the interfaces Jellyfin considers internal. | Fix the LAN networks and bind address settings so they include the address your devices use. |

**Network causes** (no log message):

- **Different subnets or VLANs.** SSDP multicast stays on one subnet. A device on a guest Wi-Fi or another VLAN won't see the server unless your router forwards multicast (an mDNS/SSDP relay). Some mesh Wi-Fi systems and access points filter multicast between wired and wireless clients; look for "IGMP snooping" or "multicast enhancement" settings.
- **Docker.** Use `network_mode: host`. Port mapping isn't enough, because multicast replies can't be mapped into a bridged network.
- **Firewall.** Allow inbound UDP 1900 and TCP 8096 (or your HTTP port) from the LAN. With `ufw`: `sudo ufw allow from 192.168.1.0/24 to any port 1900 proto udp` and the same for 8096 over TCP, using your own subnet.
- **Slow discovery.** Some devices only look when they start and miss the server's periodic announcement. In the plugin settings, lowering **Alive message interval** (for example to 30 seconds) makes Jellyfin announce itself more often. Make sure **Blast alive messages** is ticked.
- **Several network interfaces.** With **Send only to matched host** ticked (the default), the server answers each search from the interface on the searching device's subnet. If your device still sees an unreachable address, try unticking it, or limit Jellyfin's bind addresses to the LAN interface.

**Test from another machine.** `gssdp-discover -i <interface> --timeout=5 -t urn:schemas-upnp-org:device:MediaServer:1` (from the `gupnp-tools` package) lists DLNA servers on the network. If Jellyfin shows up there but not on your device, the problem is on the device side or between them.

---

## 3. The server shows up but browsing fails

### 3.1 The device shows an error, or the server disappears when opened

- **Base URL.** Jellyfin's own networking docs list a Base URL as known to break DLNA. Remove it and restart.
- **LAN networks.** The DLNA endpoints answer anonymous requests only from addresses Jellyfin counts as local (the LAN networks setting in Dashboard > Networking). A device outside those ranges is refused.
- **Firewall on the HTTP port.** Discovery uses UDP 1900, but everything after it uses the HTTP port. Check that TCP 8096 is open to the LAN.
- **Reverse proxy only.** DLNA devices talk to Jellyfin's own HTTP port directly. A proxy in front doesn't matter, but Jellyfin itself must listen on the LAN address.

### 3.2 The library is empty, or it's the wrong user's library

The plugin chooses whose library a device sees:
1. the `UserId` in the device's profile, if set;
2. otherwise the **Default user** in the plugin settings;
3. otherwise the first administrator.

Set the **Default user** in the plugin settings to the user whose libraries you want devices to see, and make sure that user has access to them. If you put a `UserId` in a custom profile, it must be a valid user id: a malformed value makes browsing fail for that device.

### 3.3 New items don't appear

The plugin tells devices the library has changed only once an hour, and never sends change notifications. A device that caches the listing may show old content. Go back to the top level, or restart the device's media app.

### 3.4 Strange folder names, missing artwork, or the device crashes on large folders

These are usually profile issues:
- The device doesn't understand album or genre folders: set `RequiresPlainFolders` to `true` in its profile.
- Too many image entries per item: set `EnableSingleAlbumArtLimit` to `true`.
- No artwork for songs and videos: set `EnableAlbumArtInDidl` to `true`.

See section 7 for how to give a device its own profile.

---

## 4. An item won't play from the device

### 4.1 "Unsupported format", or nothing happens

1. **Find out which profile the device got.** With debug logging on, look for `Found matching device profile: <name>` or `No matching device profile found.` near the time you browsed. "No matching" means the Generic Device profile, which offers every file as is. Many devices then refuse files they can't play.
2. **Look at the stream address.** In the debug log or the device's info screen, `Static=true` means Jellyfin sent the original file; otherwise it's a transcode.
3. **Fix the profile.** Narrow `DirectPlayProfiles` to what the device really plays, so the rest is transcoded. See the profile reference.
4. **Labels.** Some devices refuse a stream because of its MIME type or DLNA format name, even when they could play it. A `ResponseProfile` can change those labels.

The log message `Describing <name> without a resource, its media source cannot be streamed` means Jellyfin couldn't work out any way to stream that item, often because the file is missing or unreadable. Check the item plays in the Jellyfin web client.

### 4.2 It starts, then stops or stutters

- **Bitrate.** Lower `MaxStreamingBitrate` in the profile so Jellyfin transcodes high-bitrate files. Wi-Fi is the usual bottleneck.
- **Transcoding too slow.** Check the ffmpeg log for the item in Jellyfin's log folder. Hardware acceleration (Dashboard > Playback) might help.
- **Live TV and internet streams** depend on the source. Test the same item in the web client.

### 4.3 Seeking doesn't work

This is expected for transcoded video: the plugin deliberately tells devices that transcoded video can't be seeked, because some players hang when they try. Seeking works on files sent as they are. To get seeking for a particular device, make its profile direct-play the formats you care about.

### 4.4 No subtitles

Few DLNA devices support subtitles well. What works depends on the profile's `SubtitleProfiles`:
- `External` subtitles are listed beside the video; the device has to support that. Samsung TVs want `didlMode="CaptionInfoEx"`.
- `Encode` burns the subtitles into the picture. This always works but forces a video transcode.

The subtitle track is chosen on the server (the user's default language settings). Most devices can't switch tracks.

---

## 5. Play To: the renderer doesn't appear in the cast menu

- **Enable Play To** must be ticked in the plugin settings.
- **Is it a renderer?** Only devices that announce themselves as `MediaRenderer` appear. Many TVs and speakers are only renderers while their DLNA or "media sharing" feature is switched on.
- **Wait.** The plugin searches every **Client discovery interval** (60 seconds by default) and also hears the renderer's own announcements. A newly switched-on renderer can take up to a minute.
- **Firewall.** Renderers answer the plugin's search from their own address to a random port on the server, not to port 1900. A firewall that blocks unsolicited inbound UDP can drop those answers. The renderer's periodic announcements to port 1900 still get through, so it may appear only after several minutes. Allowing all UDP from the LAN subnet fixes this.
- **Log messages:**

| Log message | Meaning |
|---|---|
| `DLNA Session created for <name> - <model> using profile <profile>` | The renderer was found and is now a Jellyfin session. It should be in the cast menu. |
| `Ignoring device as it reported no description location.` / `Ignoring device as xml response is invalid.` | The renderer's announcement or its description XML couldn't be used. |
| `Error creating PlayTo device.` | Fetching the renderer's description or its service details failed. Often a renderer that is half asleep, or a firewall on the renderer. |
| `No matching device profile found. The default will need to be used.` | Found, but no profile matched. It still works, with the Generic Device profile. The message lists the renderer's details, which you can use to write a profile. |

- **Cast menu shows the device but not for this item.** The cast menu only offers renderers whose profile allows the item's media type (`SupportedMediaTypes`). If the log shows `Profile <name> declares no playable media type in "..."`, the profile's `SupportedMediaTypes` is wrong.

---

## 6. Play To: casting misbehaves

| Symptom | Likely cause | What to try |
|---|---|---|
| Nothing plays; the log shows `Device answered <status> to POST ... with UPnP error <code>: <description>` | The renderer refused a command. UPnP error 714 means it refused the media type. | Check the profile matches the renderer, and narrow its direct-play formats. |
| The next track doesn't start, or there's a gap | The renderer refused the "next track" command (`Failed to announce the next track, the server will advance the playlist itself`). Jellyfin then starts the next track when the current one ends. | Usually harmless: expect a short gap. |
| Pause, volume or position in Jellyfin lag behind the renderer | The plugin learns the renderer's state by asking it about every 10 seconds (volume about every 5). | Expected. Changes made on the renderer itself show up late. |
| Seeking jumps back to the start, or the log says `did not start playing within ... not seeking to ...` | For a transcode, seeking restarts the stream at the new position. Some renderers are slow to start again. | Direct-play formats seek more reliably. |
| The session disappears from Jellyfin | The renderer stopped answering three polls in a row, or announced it was leaving. | Check the renderer's power-saving settings. It comes back when it's found again. |
| `Renderer <name> moved to <location>, recreating its session` | The renderer's address changed (new DHCP lease). | Harmless. A DHCP reservation for the renderer avoids it. |

---

## 7. Profile problems

| Symptom | Cause | Fix |
|---|---|---|
| A profile you added or changed has no effect | Profiles are read only at start-up. | Restart Jellyfin. |
| `Error parsing profile file: <path>` | The XML is malformed, or an enum value is misspelled (for example `type="audio"` instead of `Audio`). The whole file is skipped. | Fix the file. The exception in the log names the line. |
| `Profile file <path> could not be read, retrying without its ... empty attributes ...` | An older (10.8-era) profile with empty attributes. The plugin fixed it on the fly. | Optional: remove the empty attributes to silence the warning. |
| `Profile <name> declares no Identification and can never be matched to a device` | The profile has no `<Identification>`. | Add one. Without it, the profile is never used. |
| `Error evaluating regex pattern <pattern>` | An identification field isn't a valid regular expression. | Escape special characters such as `(`, `)`, `+`, `?` with `\`. |
| A setting seems ignored | The element name is misspelled (the reader drops unknown names silently), or it's one of the settings that has no effect (see the profile reference, section 16). | Check spelling and case. |
| The wrong profile is used | Profiles are tried in order: your own profiles first, then the shipped ones, each sorted by `<Name>`. The first match wins. | Make your profile's identification narrower, or give a user profile the same identification to override a shipped one. |
| Your edits to a shipped profile vanished | Shipped profiles live in the plugin's own folder, which a plugin update replaces. | Keep your profiles in `plugins/configurations/dlna/user/`. |

---

## 8. Limits that settings can't fix

These come from how the plugin works today. They're useful to know before spending time on settings.

- **Same network only.** DLNA has no remote access.
- **IPv4 only.** The plugin doesn't announce or discover over IPv6.
- **HTTP only**, and no Base URL.
- **No change notifications.** Devices aren't told when the library changes; the update counter changes once an hour.
- **Play To learns state by polling** about every 10 seconds.
- **Transcoded video can't be seeked** by the device.
- **Profiles load once**, at start-up.
- **Station or song names on renderers.** What a renderer displays depends on how it reads stream metadata; Sonos, for example, shows the stream address instead of the station name for some radio streams.

---

## 9. Reporting a problem

When asking for help, include:

1. Jellyfin version, plugin version, and how Jellyfin runs (package, Docker with host networking, Windows).
2. The device's make and model, and whether it browses Jellyfin or you cast to it.
3. The debug log from start-up through the failure (section 1.1), with the `Registering publisher`, profile and error lines.
4. For a Play To renderer: the `No matching device profile found` line (it lists the renderer's details), or its description XML.
5. For a media server device: its request headers from the debug log.
6. If it's a playback problem: the item's media info from the Jellyfin web client, and the ffmpeg log if it was transcoded.

Remove anything private before posting: addresses outside your LAN, user names and API keys (stream addresses can contain an `ApiKey` parameter).
