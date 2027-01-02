# OpenWave P2P Radio

OpenWave P2P Radio combines Caster and Tuner in a single desktop application for Windows, Linux, and macOS. Caster broadcasts live microphone audio or local recordings. Tuner receives signed radio streams, plays local files, and automatically relays verified network audio to downstream peers as a Tuner Relay. Discovery is optional.

## Starting the application

Extract the release ZIP for the operating system and architecture. From the `OpenWave P2P Radio` folder, run `openwave-p2p-radio.exe` on Windows or `./openwave-p2p-radio` on Linux. On macOS, open the universal DMG at the root of the extracted ZIP and drag `OpenWave P2P Radio.app` to the Applications folder as shown in the DMG window. Published packages include the native audio runtime. Separate instances can run on the same computer, allowing local listening while another instance broadcasts.

## Broadcasting and listening

1. In Station, choose a station name and reachable host for the invitation. Automatic LAN detection is the default. A manual IPv4 address or hostname may include an external UDP port, such as `radio.example.com:9000`. The local Caster port remains 43120. Clearing the host and leaving the field restores automatic detection. A selected public STUN mapping takes priority.
2. In Caster, select the microphone and Go live, or select a local file, folder, or playlist and start RECAST. See [Microphone Processing](MICROPHONE-AUDIO-PROCESSING.md) and [Audio Files and Recording](AUDIO-FILE-FORMATS.md). Headphones help prevent microphone feedback.
3. Share the station invitation. In a separate instance, paste it into Tuner and select Join. Discover can also scan the LAN or browse a directory. Listen offline plays local files without peer traffic or directory registration.
4. Stop current session ends the active broadcast or playback. The Station workspace remains accessible while streaming. The persistent status panel displays connection health, current audio, and peer statistics.

Caster input selection can be prepared during RECAST for the next LIVE session. Caster network limits and Tuner Relay limits are independent and are configured before starting a session. The [Capacity Estimator](CAPACITY-ESTIMATOR.md) helps choose a downstream limit. Tuner relaying is automatic during verified network audio. The host field under Relay options follows the same behavior as the host field in Station, using UDP 43122 by preference. If that port is occupied, Tuner uses an available port and does not advertise an invalid manual forwarding endpoint. A Tuner Relay invitation becomes available after verified audio arrives. See [Networking and Security](NETWORK-SECURITY.md) for reachability and privacy limitations.

## Directory registration

The Station workspace contains independent `Broadcasts` and `Tuner relays` checkboxes. Both default to disabled. The relevant checkbox can be changed during an active session without interrupting audio or peer connections. Directory publication requires an eligible advertised endpoint and, for Tuner Relay, recent verified audio. The Discover browse URL is separate from the registration URL.

During an active session, editing the registration URL creates a draft. Apply appears only when the text differs from the active URL. Selecting Apply or pressing Enter commits a valid HTTPS or loopback HTTP address. Until then, the current directory remains in use. Stopping a session hides Apply and retains the entered text for the next session. Failed registration attempts retry automatically and the status indicates pending, failure, or success. Withdrawal runs independently of session shutdown. See [Discovery](DISCOVERY.md) for lease behavior.

## Finding and saving stations

Discover groups endpoints by station identity rather than treating every relay as a separate station. Expand a station to inspect its available routes. Selecting a station prefers the Caster endpoint. Selecting an individual endpoint gives that route initial priority without preventing failover. Page size can be set to 10, 25, or 50 stations. Local paging uses cached results, and Load more requests additional results up to the 200-station cache limit. LAN and directory results can be browsed while listening. An explicit successful directory browse followed by joining a result enables directory-assisted candidate refresh for that listening session. A saved directory URL alone does not initiate queries.

Favorites stores station identities and known endpoints independently of current search results. Add a station from Discover, the current Tuner session, or an invitation. Refresh uses the saved station identity to look up endpoints in the configured directory and optionally scans the LAN without starting playback. Stations remain saved even when no endpoint is currently available. Favorite entries are not proof of reachability or operator identity. Direct invites and saved alternatives can still work without Discovery.

## Invitations and website sharing

In Station, the desktop application generates a direct `openwave://join/...` URL and Markdown or HTML website snippets. Markdown offers two button and two banner styles. HTML offers a station card and two compact buttons. The preview and copy action use the same invitation. HTTPS sharing links open the [Link Gateway](https://stevenjdh.github.io/OpenWave-P2P-Radio/listen/), which hands off the original invitation to the desktop application rather than streaming audio. The full invitation is URL-encoded in the `#invite=` fragment, with an optional display name. The fragment is not sent in the normal HTTP request, but anyone holding the full link can inspect it. Previously shared links do not update when an advertised address changes. The Link Gateway also provides a [dedicated tool](https://stevenjdh.github.io/OpenWave-P2P-Radio/) for creating shareable links and QR codes.

Use Settings to register or unregister the operating system's `openwave` URL handler. If the executable is ever moved, select `Update URL handler` if Settings detects that the registration is pointing to a different location. On Windows, select OpenWave P2P Radio under Apps > Default apps for `OPENWAVE` links if necessary. Linux requires an XDG-compatible desktop and `xdg-mime`. macOS uses the packaged app and Launch Services. An external invitation can be opened in an existing or new instance, with an active broadcast protected from interruption. A browser may request confirmation before opening the application.

## Playback diagnostics

Tuner visualization offers Spectrum, Neon waveform, Amber pulse, and Dancing sheep. Each responds to decoded playback audio and does not change the stream, recording, or relaying. The selected style is saved. The visualizer clears when playback stops or stalls.

| Diagnostic | Meaning |
|---|---|
| Originated frames | Signed Caster frames produced, including when no children are connected |
| Verified | Received frames accepted by origin verification and sequencing |
| Played / Concealed | Normal decoded frames and locally generated packet-loss concealment (PLC) frames submitted to playback |
| Jitter target | Target number of queued 20 ms frames |
| Failovers | Changes of upstream parent after failure |
| Capture underruns | LIVE input blocks with insufficient captured samples |

Played and Concealed are cumulative session counters. Concealment can result from loss, late packets, reordering, or scheduling problems, so it is not a measured network loss percentage. Neither counter proves that the speaker physically emitted sound. Persistent increases in Concealed warrant checking network stability, CPU load, and the audio device. When connected without audible playback, check verified frames, buffering, and output volume.

## Settings and identity

Preferences are saved on normal shutdown, including the window mode, source paths, recording options, microphone settings, directory registration, and separate peer limits. The last normal or maximized window state is restored, even if the application was minimized at shutdown. Search text and invitation entry fields are not persisted. Close all instances before editing shared files.

| Platform | Typical preferences path |
|---|---|
| Windows | `%APPDATA%\OpenWave P2P Radio\settings.json` |
| Linux | `$XDG_CONFIG_HOME/OpenWave P2P Radio/settings.json` (normally `~/.config/OpenWave P2P Radio/settings.json`) |
| macOS | Per-user .NET ApplicationData directory, typically `~/.config/OpenWave P2P Radio/settings.json` |

Invalid JSON is backed up before replacement, and defaults are restored with a warning. An unreadable file or unsuccessful backup is protected from overwrite. The station key (`station-identity.txt`) and Tuner Relay publisher key (`relay-publisher-identity.txt`) are separate files in the per-user `OpenWave P2P Radio` local application-data directory. Keep private backups. Regenerating the station identity while idle invalidates existing invitations. See [Networking and Security](NETWORK-SECURITY.md#identity-and-privacy).

## Command-line options

| Argument | Description |
|---|---|
| `openwave://join/...` | Open a station invitation (Windows and Linux). Existing instances may receive the invitation. |
| `--openwave-new-instance "<URI>"` | Open the supplied invitation in a separate instance rather than forwarding it. |

Most settings are configured in the graphical interface. macOS delivers external invitations through the application bundle's URL handler.

## Environment variables

| Environment variable | Default | Description |
|---|---|---|
| `OPENWAVE_STUN_HOST` | Unset | STUN server hostname or IP address. Enables public IPv4/UDP mapping discovery. |
| `OPENWAVE_STUN_PORT` | `3478` | STUN server UDP port. |
| `OPENWAVE_STUN_ADVERTISE` | Unset | Set to `1` to advertise the discovered public endpoint. |
| `OPENWAVE_REVERSE_UPLINK_HOST` | Unset | Public Relay hostname or IP address. Enables authenticated reverse uplink. |
| `OPENWAVE_REVERSE_UPLINK_PORT` | `43122` | Destination UDP port for reverse uplink. |
| `OPENWAVE_TUNER_RELAY_IDENTITY_PATH` | Unset | Overrides the persistent Tuner Relay publisher identity file location. Default: `relay-publisher-identity.txt` in the per-user `OpenWave P2P Radio` local application-data directory. |

Restart the application after changing environment variables. STUN discovers an observed IPv4/UDP mapping and does not guarantee inbound reachability. [Reverse Uplink](REVERSE-UPLINK.md) is a separate connection option.
