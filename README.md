<div align="center">
  <img src="Banner.png" width="1280px" alt="OpenWave P2P Radio" />
</div>
<br />

<p align="center">
  <img alt="build" src="https://github.com/StevenJDH/OpenWave-P2P-Radio/actions/workflows/dotnet-build-sonar-workflow.yml/badge.svg" />
  <img alt="GitHub release (latest by date including pre-releases)" src="https://img.shields.io/github/v/release/StevenJDH/OpenWave-P2P-Radio?include_prereleases" />
  <img alt="GitHub All Release" src="https://img.shields.io/github/downloads/StevenJDH/OpenWave-P2P-Radio/total" />
  <a href="https://app.codacy.com/gh/StevenJDH/OpenWave-P2P-Radio/dashboard?utm_source=gh&amp;utm_medium=referral&amp;utm_content=&amp;utm_campaign=Badge_grade">
    <img alt="Codacy Code Quality Grade" src="https://app.codacy.com/project/badge/Grade/c3b86507b0184e6e851e378a5615a73a" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Quality Gate Status" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&amp;metric=alert_status" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Maintainability Rating" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&amp;metric=sqale_rating" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Reliability Rating" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&amp;metric=reliability_rating" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Technical Debt" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&amp;metric=sqale_index" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Code Violations by Severity" src="https://img.shields.io/sonar/violations/StevenJDH_OpenWave-P2P-Radio?format=long&amp;server=https%3A%2F%2Fsonarcloud.io" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Security Rating" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&amp;metric=security_rating" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Vulnerabilities" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&amp;metric=vulnerabilities" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="Coverage" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&metric=coverage" />
  </a>
  <a href="https://sonarcloud.io/summary/new_code?id=StevenJDH_OpenWave-P2P-Radio">
    <img alt="SonarCloud Lines of Code" src="https://sonarcloud.io/api/project_badges/measure?project=StevenJDH_OpenWave-P2P-Radio&amp;metric=ncloc" />
  </a>
  <img alt="Maintenance" src="https://img.shields.io/badge/yes-4FCA21?label=maintained&style=flat" />
  <img alt="GitHub" src="https://img.shields.io/github/license/StevenJDH/OpenWave-P2P-Radio" />
</p>

<p align="center">
    <a href="#features"><b>Features</b></a> •
    <a href="#compatibility"><b>Compatibility</b></a> •
    <a href="#quick-start"><b>Quick Start</b></a> •
    <a href="#openwave-components"><b>Components</b></a> •
    <a href="#nats"><b>NATs</b></a> •
    <a href="#recording-audio"><b>Recording Audio</b></a> •
    <br />
    <a href="#containers"><b>Containers</b></a> •
    <a href="#disclaimer"><b>Disclaimer</b></a> •
    <a href="#contributing"><b>Contributing</b></a> •
    <a href="#faq"><b>FAQ</b></a> •
    <a href="#donate"><b>Donate</b></a>
</p>

OpenWave P2P Radio is a free and open-source platform for decentralized radio. Stations can be created and tuned into without needing user accounts or a central streaming service. Traditional internet radio relies on a central server to deliver audio to every listener. In contrast, peer-to-peer (P2P) radio allows listeners to share the broadcast with others while tuning in. This distributes bandwidth requirements across participating devices and reduces the load on the broadcaster. As a result, stations can reach larger audiences without relying on dedicated streaming infrastructure. The desktop application combines broadcasting and listening capabilities. Supported features include live audio, audio file broadcasts, recording, and station discovery. Broadcasts can operate independently on local networks or reach audiences across the internet. Optional relay services help extend distribution, while an optional station directory makes broadcasts easier to discover. Dedicated headless applications are also available for broadcasting and relaying audio without a graphical interface. The project aims to make independent radio broadcasting more accessible through an open, decentralized, and community-driven approach to audio distribution.

> [!NOTE]  
> OpenWave P2P Radio is designed for public, account-free broadcasting, not confidential communications or restricted-access streams. Audio is not encrypted, and public streams can be listened to, recorded, and retransmitted by others. See [Networking and Security](docs/NETWORK-SECURITY.md) for security protections, trust boundaries, and operational limitations.

<table>
  <tr>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-station-windows.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-station-windows.png" width="260" alt="Manage Station"/>
      </a><br>
      <b>Manage Station</b><br>
      Configure the station.
    </td>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-caster-windows.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-caster-windows.png" width="260" alt="OpenWave Caster"/>
      </a><br>
      <b>OpenWave Caster</b><br>
      Live or recast.
    </td>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-tuner-windows.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-tuner-windows.png" width="260" alt="OpenWave Tuner"/>
      </a><br>
      <b>OpenWave Tuner</b><br>
      Listen and relay.
    </td>
  </tr>
  <tr>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-discover-windows.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-discover-windows.png" width="260" alt="Discover Stations"/>
      </a><br>
      <b>Discover Stations</b><br>
      Nearby or online.
    </td>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-favorites-windows.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-favorites-windows.png" width="260" alt="Favorites Stations"/>
      </a><br>
      <b>Favorites Stations</b><br>
      Quickly access broadcasts.
    </td>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-settings-windows.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-settings-windows.png" width="260" alt="Url Handler"/>
      </a><br>
      <b>Url Handler</b><br>
      Handles invitation links.
    </td>
  </tr>
  <tr>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-discovery-windows.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-discovery-windows.png" width="260" alt="Station Directory"/>
      </a><br>
      <b>Station Directory</b><br>
      Connect broadcasters worldwide.
    </td>
    <td align="center">
      <a href="https://raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/screenshots/openwave-link-gateway-qr-code.png" title="Ctrl/Cmd + Click to open in a new tab.">
        <img src="screenshots/openwave-link-gateway-qr-code.png" width="260" alt="Station Directory"/>
      </a><br>
      <b>Station Invitation</b><br>
      Gateway wrapped hand-offs.
    </td>
    <td align="center">
      <a href="./screenshots/">More...</a>
    </td>
    <td align="center">
    </td>
  </tr>
</table>

[![Buy me a coffee](https://img.shields.io/static/v1?label=Buy%20me%20a&message=coffee&color=important&style=flat&logo=buy-me-a-coffee&logoColor=white)](https://www.buymeacoffee.com/stevenjdh)

## Features highlights

### General

* Cross-platform desktop application with integrated Caster and Tuner capabilities.
* Real-time microphone noise gate and [Noise Suppression](src/OpenWave.NativeRNNoise) using local, AI neural network-based processing.
* Select between different audio visualizers, including a retro-style dancing sheep.
* Headless Caster for unattended RECAST audio-file broadcasting.
* Optional headless Relay for unattended peer distribution.
* Support for adding stations to a favorites list and checking their status.
* Optionally set the application as the default for `openwave://` invitation links.
* Use the [Link Gateway](./docs/OPENWAVE-P2P-RADIO.md#invitations-and-website-sharing) to extend invitation link compatibility and features.
* Generate shareable buttons and banners for Markdown pages and websites to tune into stations.
* Audio recording, offline listening, and folder/M3U recasts with shuffle and repeat.
* Custom audio-only [FFmpeg](src/OpenWave.NativeFFmpeg) builds optimized for size and bundled with application releases.
* Natively compiled AOT builds for Windows, macOS, and Linux.

### Networking

* Account-free live radio with peer-assisted UDP unicast distribution.
* Automatic listener-to-listener packet relaying without transcoding.
* Optional authenticated reverse uplink connects Casters behind NAT or CGNAT to public Relays.
* LAN discovery and direct invitations without mandatory internet services.
* Optional HTTPS station directory for broader discovery and relay fallback.
* Adaptive jitter buffering, packet-loss concealment, and upstream failover to known station endpoints.
* Low-latency UDP forwarding with per-peer queues, bounded buffering, and stale packet dropping.
* RFC 5389/8489-compatible STUN-assisted public IPv4/UDP mapping discovery and endpoint advertisement.

### Security

* Persistent station identities with ECDSA P-256 origin-signed LIVE/RECAST audio frames protecting integrity/authenticity.
* Signed session epochs, sequence numbers, and replay protection reject duplicate or stale audio packets.
* Nonce-bound UDP handshakes and session controls reduce blind off-path spoofing.
* Bounded cryptographic verification workloads, malformed-packet rejection, and per-IP JOIN rate limiting.
* Per-peer bandwidth limits and disconnection after repeated send failures.
* Configurable peer limits and automatic upstream cooldowns.
* Source-signature verification across multiple relay hops without sharing broadcaster private keys.
* Publisher-signed directory registrations protect entry ownership and prevent unauthorized changes.
* One-time server challenges prevent replay, with automatic challenge rotation enabling single-request refreshes.
* Layered directory admission limits per client IP, authenticated publisher, and globally.
* Relays at any depth own and sign their own directory leases, but only the station key signs station metadata.
* Self-certifying station IDs and trusted invitations protect against station identity substitution.

## Compatibility

Below is a list of supported platforms for all OpenWave applications and services.

| Platform   | Supported?  |
|------------|:-----------:|
| ![Windows](https://img.shields.io/badge/Windows-0078D6?style=flat&logo=data:image/svg%2bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCI+PHBhdGggZmlsbD0iI2ZmZiIgZD0iTTEgNC41IDEwLjUgM3Y4SDF6bTExLTEuNzVMMjMgMXYxMEgxMnpNMSAxM2g5LjV2OEwxIDE5LjV6bTExIDBoMTF2MTBsLTExLTEuNzV6Ii8+PC9zdmc+&logoColor=white) | ✅ |
| ![Linux](https://img.shields.io/badge/Linux-FCC624?style=flat&logo=linux&logoColor=black) ![KDE](https://img.shields.io/badge/KDE%20Plasma-4B6EAF?style=flat&logo=kde&logoColor=black) ![GNOME](https://img.shields.io/badge/GNOME%20Desktop-E95420?style=flat&logo=gnome&logoColor=black) | ✅ |
| ![macOS](https://img.shields.io/badge/macOS-000000?style=flat&logo=apple&logoColor=F0F0F0) | ✅ |

## Quick start<a id="quick-start"></a>

Download and launch the OpenWave P2P Radio desktop application for the appropriate operating system from the [Releases](https://github.com/StevenJDH/OpenWave-P2P-Radio/releases) page.

### Listen to a station

1. Open Discover to browse available stations or use the LAN Scan feature to find broadcasts on the local network.
2. Select a station and join, or paste a station invitation into Tuner and click `Join station`.
3. Enjoy the broadcast.

### Try a local broadcast

1. Launch two instances of the application on the same computer or start the application on two computers connected to the same local network.
2. In the first instance, open Station and enter a station name, then switch to Caster, select an audio source, and click `Go live`.
3. In the second instance, use Discover to find and join the station, or copy the station invitation from the first instance and join using Tuner.

Use headphones when broadcasting from a microphone to avoid audio feedback. For additional features, configuration options, and usage guides, see the [Documentation](docs/).

## OpenWave components

OpenWave P2P Radio includes a desktop application for broadcasting and listening to radio, a headless Caster for broadcasting audio files, an optional HTTP station directory for discovering broadcasters and relays, and an optional headless Relay for distributing audio to additional listeners. Caster, Discovery, and Relay are also available as multi-architecture Docker container images for AMD64 and ARM64 deployments.

Additional guides covering audio formats, networking, security, capacity planning, logging, and deployment are available in the [Shared Documentation](docs/README.md#shared-references).

### 📻 OpenWave P2P Radio

The main desktop application combines Caster and Tuner functionality for broadcasting and listening to live radio and recasts. Stations can be discovered over the local network, through an optional directory, or joined directly using an `openwave://join/...` invitation link.

Run locally:

```bash
./openwave-p2p-radio
```

On Windows, run `openwave-p2p-radio.exe`. On macOS, launch `OpenWave P2P Radio.app`.

Use the Station interface to manage station details, share the generated invitation, and optionally register active broadcasts or Tuner relays with a station directory. Start broadcasting from the Caster interface. Use the Discover interface to browse available stations locally or online, and the Tuner interface to connect through an invitation link or a discovered station while relaying the stream for downstream peers.

Documentation: [Desktop Application](docs/OPENWAVE-P2P-RADIO.md).

### 📡 OpenWave Discovery

An optional, lightweight HTTP station directory for registering and discovering OpenWave broadcasters and relays. Discovery provides station listings without routing audio traffic. Registrations have a 42-second time-to-live (TTL) and require periodic renewal.

Run locally:

```bash
./openwave-discovery --urls http://127.0.0.1:5080
```

To enable directory registration, open the Desktop application's Station interface, enter `http://127.0.0.1:5080` under `Directory registration`, and enable `Broadcasts` under `Register with directories` before starting a broadcast. The Caster automatically registers the station and refreshes it every 12 seconds, allowing other users to find it through Discover and connect using Tuner. Enable `Tuner relays` separately to publish an independently owned Tuner Relay under the original station. The headless Relay can also optionally integrate with Discovery to advertise itself. A registry outage does **not** interrupt established UDP audio. A new connection without LAN or a known reachable invite may fail to discover a station.

> [!IMPORTANT]
> For public deployments, TLS/HTTPS, a reverse proxy, DDoS protection, and rate limiting are recommended.

> [!TIP]
> Prefer `OPENWAVE_DISCOVERY_TRUSTED_PROXIES` for secure client IP forwarding. Without either forwarding mode, Discovery uses the socket IP for rate limiting, which is typically the proxy's IP when behind one. By default, registration limits are 120/minute per client IP, 120/minute per authenticated publisher, and 12,000/minute globally. Directory queries have independent limits of 120/minute per client IP and 12,000/minute globally. Clients sharing a public NAT address also share its IP allowances. See [Network Limits](docs/NETWORK-LIMITS.md) for configuration details.

Documentation: [Station Directory](docs/DISCOVERY.md).

### ▶️ OpenWave Caster

A headless casting application for RECAST from audio files, folders, and M3U/M3U8 playlists. It does not need a microphone or playback device. For local executable deployments, see [FFmpeg Runtime](docs/AUDIO-FILE-FORMATS.md#ffmpeg-runtime). Container deployments already include FFmpeg.

```bash
./openwave-caster --source /music --name "My OpenWave Station" --repeat
```

The Caster prints a station invitation, accepts downstream peers, and can register with Discovery or connect to a reverse-uplink Relay.

> [!TIP]
> When deploying OpenWave Relay in containers, configure a persistent identity file using `--identity-path` or `OPENWAVE_RELAY_IDENTITY_PATH` on a private, writable volume. This preserves registration ownership across container replacements and restarts. Protect identity files and backups, as they contain private signing keys.

Documentation: [Headless Caster](docs/HEADLESS-CASTER.md).

### 🔁 OpenWave Relay

An optional headless peer-to-peer audio relay for extending the reach of an existing broadcast. The Relay receives signed, compressed audio packets from an upstream broadcaster or relay and forwards them to additional listeners, without transcoding or requiring an audio device.

Start a relay using an existing broadcaster invitation:

```bash
./openwave-relay --invite "openwave://join/PASTE-THE-FULL-LINK" [--host 192.168.x.x] --port 43122
```

The relay prints a separate invitation containing its own endpoint, allowing Tuners to connect through it rather than directly to the original broadcaster. A reachable upstream broadcaster or relay is required. For internet connections, the relay's UDP port (default 43122) must be accessible to downstream listeners. Discovery integration is optional, but is done using the `--directory` argument to advertise itself as another endpoint.

Documentation: [Headless Relay](docs/HEADLESS-RELAY.md).

## Network connectivity<a id="nats"></a>

OpenWave P2P Radio distributes audio directly between peers over UDP without relying on a central streaming server. Connectivity depends on network conditions, including router configuration, NAT, and firewall restrictions. Several connection methods are supported to accommodate different network environments:

- **Local networks:** Devices on the same LAN can discover stations using the LAN Scan feature or connect directly using an invitation containing a private IPv4 address.
- **Direct internet connections:** Casters with a public IPv4 address can make their listening port accessible through router port forwarding, where necessary, and advertise their public DNS name or IP address.
- **STUN-assisted discovery:** Optional STUN support (RFC 5389/8489) helps identify public IPv4 addresses and port mappings, which may allow direct peer connections without manual port forwarding.
- **Peer relaying:** Tuner Relays and headless Relays extend the reach of a broadcast by forwarding verified audio to additional listeners without transcoding.
- **Reverse uplink:** Casters behind NAT or Carrier-Grade NAT (CGNAT) can initiate an authenticated outbound connection to a publicly reachable Relay, allowing listeners to connect even when the Caster is not directly accessible.
- **Station discovery:** The optional OpenWave Discovery directory helps listeners find stations and their available endpoints without carrying audio traffic or acting as a NAT traversal service.

Although STUN-assisted discovery and reverse uplink improve connectivity, restrictive firewalls and networks that block UDP may still prevent connections. See [Networking and Security](docs/NETWORK-SECURITY.md) and [Reverse Uplink](docs/REVERSE-UPLINK.md) for configuration guidance, connectivity requirements, and supported network scenarios.

## Audio recording and supported formats<a id="recording-audio"></a>

Optional audio recording is available for both Caster and Tuner in MP3, M4A (AAC), WAV (PCM), and FLAC formats, with configurable quality settings. The default recording format is MP3 at 128 kbps. Audio transmitted between peers uses Opus, regardless of the selected recording format. A custom audio-only build of FFmpeg is bundled with the applications that require it to reduce application size and eliminate the need for a separate installation. Recordings are finalized when stopped successfully, with partial files retained for possible recovery if finalization fails or recording is interrupted. See [Audio File Formats](docs/AUDIO-FILE-FORMATS.md) for supported formats, quality settings, and recovery instructions.

## Container registries<a id="containers"></a>
OpenWave Caster, Discovery and Relay container images are hosted on the following platform:

* **GitHub Container Registry** - [ [OpenWave Caster](https://github.com/users/StevenJDH/packages/container/package/openwave-caster) ] [ [OpenWave Discovery](https://github.com/users/StevenJDH/packages/container/package/openwave-discovery) ] [ [OpenWave Relay](https://github.com/users/StevenJDH/packages/container/package/openwave-relay) ]

For production use cases, it is not recommended to pull an image with the `:latest` tag, or no tag since these are equivalent.

## Disclaimer
OpenWave P2P Radio is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details.

## Contributing
Thanks for your interest in contributing! There are many ways to contribute to this project. Get started [here](https://github.com/StevenJDH/.github/blob/main/docs/CONTRIBUTING.md).

## Do you have any questions?<a id="faq"></a>
Many commonly asked questions are answered in the FAQ:
[https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ](https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ)

## Want to show your support?<a id="donate"></a>

|Method          | Address                                                                                   |
|---------------:|:------------------------------------------------------------------------------------------|
|PayPal:         | [https://www.paypal.me/stevenjdh](https://www.paypal.me/stevenjdh "Steven's Paypal Page") |
|Cryptocurrency: | [Supported options](https://github.com/StevenJDH/StevenJDH/wiki/Donate-Cryptocurrency)    |
|GitHub:         | [Sponsor @StevenJDH](https://github.com/sponsors/StevenJDH "Sponsor @StevenJDH")          |


// Steven Jenkins De Haro ("StevenJDH" on GitHub)