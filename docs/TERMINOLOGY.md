# Terminology

The terms below define application names, network roles, and directory publication throughout OpenWave P2P Radio. The [Project README](../README.md) provides the application overview, and the [Documentation Index](README.md) lists the operational and technical references.

## Applications

| Name | Description | Short reference |
|---|---|---|
| [OpenWave P2P Radio](OPENWAVE-P2P-RADIO.md) | Cross-platform desktop application combining Caster and Tuner | Desktop application |
| [OpenWave Caster](HEADLESS-CASTER.md) | Headless casting application for audio-file broadcasting | Headless Caster |
| [OpenWave Relay](HEADLESS-RELAY.md) | Headless relaying application for extending station distribution | Relay or headless Relay |
| [OpenWave Discovery](DISCOVERY.md) | Optional HTTP station directory for publishing and discovering station endpoints | Discovery or station directory |

Use OpenWave P2P Radio for the overall project rather than shortening the project name to OpenWave. Use the full application name at first mention when context is not established, and use the short reference thereafter. Project identifiers, executable names, and actual interface labels retain their exact spelling.

## Network roles

| Term | Meaning |
|---|---|
| Caster | The origin of a station's signed audio. The desktop Caster supports LIVE and RECAST, and the headless Caster supports RECAST. |
| Tuner | Listening role of the desktop application, including offline playback. |
| Tuner Relay | Relaying role of a Tuner during verified network audio reception. Relaying is automatic, while directory registration is optional. Offline playback has no relay endpoint. |
| Relay | Headless relaying application that forwards signed station audio without playback or transcoding. |
| Relay tree | Distribution topology in which a Caster, Tuner Relays, and Relays serve downstream peers. |
| Peer | Network participant. An upstream peer supplies audio, and a downstream peer receives audio. Parent and child refer to the immediate upstream and downstream connections, respectively. |
| Station | Logical broadcast identified by the Caster's station identity, independent of the number of relaying endpoints. |
| Station invitation | Shareable connection information containing the station identity, public verification key, and an endpoint. |
| Shareable link | A Markdown-compatible HTTPS wrapper for an `openwave://join/...` station invitation. It opens the [Link Gateway](OPENWAVE-P2P-RADIO.md#invitations-and-website-sharing), which offers options to launch or download the desktop application. |
| Link Gateway | A tool that generates shareable links from station invitations and acts as a gateway for tuning in to the target station or downloading the OpenWave P2P Radio desktop application. The tool is also an installable PWA with Add to Home Screen (A2HS) support for offline use. |
| LIVE | Broadcast sourced from a microphone. |
| RECAST | Broadcast sourced from local audio files. |

Capitalize Caster, Tuner, Tuner Relay, and Relay when referring to the named roles. Use lowercase relay and relays when referring generically to forwarding nodes of either relay role. Use broadcasting, listening, relaying, broadcaster, or listener for activities or people where appropriate, not as substitute names for the applications. Prefer peer when the receiving or forwarding node could be either a Tuner or a Relay. See [Networking and Security](NETWORK-SECURITY.md) for connectivity and trust boundaries.

## Directory publication

| Term | Meaning |
|---|---|
| Publisher | Caster, Tuner Relay, or Relay acting as the owner of a signed directory registration. Publisher is a registration role, not a separate application. |
| Station identity | Origin identity used by the Caster to sign audio and station metadata. |
| Publisher identity | Signing identity used to authenticate directory registration operations. The Caster uses the station identity, while the Tuner Relay and Relay use independent persistent publisher identities. |
| Endpoint | Advertised network address and port for a station's Caster, Tuner Relay, or Relay. |
| Registration or lease | Directory entry owned by a publisher for an endpoint of a station. A lease is refreshed while eligible and expires without renewal. |
| Discover | Desktop interface for browsing stations and routes. Distinct from OpenWave Discovery, the optional directory service. |

Use publisher in lowercase in running prose. The directory protocol uses the `caster` role for a Caster and the `relay` role for both a Tuner Relay and a Relay. These wire values do not change the application terminology. Discovery stores and returns registrations but does not forward audio. The [Discovery Guide](DISCOVERY.md) describes directory operation, and the [Discovery API](technical/DISCOVERY-API.md) defines registration ownership and authentication.

## Writing conventions

Use the Oxford comma in lists of three or more items. Keep technical identifiers and UI labels unchanged, including the `Tuner relays` registration option. Use concise, impersonal prose with complete paragraphs and natural editor wrapping. Prefer periods and ordinary conjunctions to semicolons or dashes used as sentence connectors. Use bold emphasis only when necessary.
