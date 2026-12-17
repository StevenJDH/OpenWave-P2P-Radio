# OpenWave Caster

OpenWave Caster (`openwave-caster`) is the headless casting application for broadcasting local audio files, folders, and M3U/M3U8 playlists as signed RECAST streams without a microphone, speaker, or graphical interface. Native release packages and container images include FFmpeg. A source build can use a staged runtime or a trusted host FFmpeg executable as described in [Audio Files and Recording](AUDIO-FILE-FORMATS.md).

## Running

```bash
./openwave-caster --source /music --name "My OpenWave Station" --repeat
```

The executable prints a station invitation for downstream peers. Shuffle and repeat are startup options. A completed pass exits normally when repeat is disabled. A source without playable audio enters standby and resumes when playable files become available. Supported formats, folder monitoring, metadata, and source behavior are described in [Audio Files and Recording](AUDIO-FILE-FORMATS.md). Stop with Ctrl+C (Control+C on macOS) or SIGTERM in containers.

Use a reachable advertised hostname or IPv4 address for remote peers. The actual listening port may differ from the externally forwarded port. Optional directory registration publishes only eligible endpoints. [Reverse Uplink](REVERSE-UPLINK.md) supports a separate outbound connection to a public Relay when direct inbound access is unavailable.

## Command-line flags

| Flag | Default | Description |
|---|---|---|
| `--source <path>` | None (required) | Local audio file, folder, or M3U/M3U8 playlist. Source type is detected automatically. |
| `--name <text>` | `OpenWave Station` | Advertised station name. |
| `--shuffle` | Disabled | Enables shuffling for each playlist pass. |
| `--repeat` | Disabled | Repeats the entire source until stopped. |
| `--host <address>` | Preferred LAN address | Advertised Caster hostname or IPv4 address. |
| `--port <number>` | `43120` | Local UDP listening port. Set to `0` for automatic port allocation. |
| `--advertised-port <number>` | Actual bound port | Externally forwarded UDP port when different from the local listening port. |
| `--max-children <number>` | `3` | Maximum number of immediate downstream peers. |
| `--peer-bytes-per-second <number>` | `65536` | Per-peer outbound bandwidth limit in bytes/s. |
| `--directory <URL>` | Unset | Optional station directory for broadcast registration. Requires HTTPS except on localhost. |
| `--identity-path <path>` | `headless-caster-identity.txt` in the per-user `OpenWave P2P Radio` local application-data directory | Overrides the persistent Caster identity file location. |
| `--uplink-host <host>` | Unset | Public Relay hostname or IPv4 address. Enables authenticated reverse uplink. |
| `--uplink-port <number>` | `43122` | Destination UDP port for reverse uplink. |
| `--stun-host <host>` | Unset | STUN server hostname or IPv4 address. Enables public IPv4/UDP mapping discovery. |
| `--stun-port <number>` | `3478` | STUN server UDP port. |
| `--stun-advertise` | Disabled | Advertises the discovered public endpoint in direct invitations and directory registrations. |
| `--help`, `-h` | Not requested | Display usage. |
| `--version` | Not requested | Display application version. |

Defaults apply in the absence of command-line and environment variable overrides. See [Network Limits](NETWORK-LIMITS.md) for accepted ranges and fixed bounds.

## Environment variables

| Environment variable | Default | Description |
|---|---|---|
| `OPENWAVE_CASTER_IDENTITY_PATH` | Unset | Override the persistent identity file. |
| `OPENWAVE_REVERSE_UPLINK_HOST` | Unset | Relay hostname or IPv4 address for reverse uplink. |
| `OPENWAVE_REVERSE_UPLINK_PORT` | `43122` | Relay destination UDP port. |
| `OPENWAVE_STUN_HOST` | Unset | STUN server hostname or IPv4 address. |
| `OPENWAVE_STUN_PORT` | `3478` | STUN server UDP port. |
| `OPENWAVE_STUN_ADVERTISE` | Unset | Set to `1` to advertise the public mapping. |

The corresponding command-line options take precedence, except that STUN advertisement can be enabled by either `--stun-advertise` or `OPENWAVE_STUN_ADVERTISE=1`. Shared [Logging Environment Variables](LOGGING.md) also apply.

## Identity and containers

The persistent `headless-caster-identity.txt` contains the private station signing key. Protect the file and its backups. Preserve the same identity across restarts and container replacements to retain station identity and invitations. An advertised address change still requires an updated invitation.

```bash
docker volume create openwave-caster-data
docker run --rm --name openwave-caster \
  -p 43120:43120/udp \
  -v /absolute/music:/music:ro \
  -v openwave-caster-data:/data \
  ghcr.io/stevenjdh/openwave-caster:main \
  --source /music --name "OpenWave Station" --host radio.example.com --repeat
```

The container runs as a non-root user and sets `XDG_DATA_HOME=/data` for persistent identity storage. Mounted media must be readable, and the identity directory must be writable by that user. Replace the illustrative public host and media path with actual deployment values. Select an available image tag using the [Container Guide](CONTAINER-LOCAL-TESTING.md). For AWS deployment and backups, see the [Terraform Guide](../Terraform/README.md).
