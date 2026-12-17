# OpenWave Relay

OpenWave Relay (`openwave-relay`) is the headless relaying application for extending an existing station by forwarding verified, signed audio datagrams to downstream peers without transcoding or using an audio device. Normal upstream mode requires a station invitation and a reachable UDP path to the Caster, a Tuner Relay, or another Relay. The station identity stays the same through every hop. The Relay prints a separate station invitation for downstream peers.

## Running

```bash
./openwave-relay --invite "openwave://join/PASTE-THE-FULL-LINK" --host relay.example.com --port 43122
```

By default, the Relay initiates an upstream connection. `--accept-uplink` instead waits for an authenticated Caster connection. A single process uses one upstream mode at a time. See [Reverse Uplink](REVERSE-UPLINK.md) for this configuration and [Networking and Security](NETWORK-SECURITY.md) for reachability and failover.

With `--directory`, the Relay independently registers its own endpoint when recent verified audio is available. Normal upstream mode also obtains alternate endpoints from the directory. Reverse-uplink mode does not query upstream candidates. Directory outages do not stop established audio. LAN advertisement is automatic when verified audio is recent.

## Command-line flags

| Flag | Default | Description |
|---|---|---|
| `--invite "<URI>"` | None (required) | Station invitation containing the station identity and public key. |
| `--host <address>` | Preferred LAN address | Advertised Relay hostname or IP address. |
| `--port <number>` | `43122` | Local UDP listening port. Set to `0` for automatic port allocation. |
| `--name <text>` | `OpenWave Relay` | Advertised Relay name. |
| `--identity-path <path>` | `headless-relay-publisher-identity.txt` in the per-user `OpenWave P2P Radio` local application-data directory | Overrides the persistent Relay publisher identity file location. |
| `--max-children <number>` | `5` | Maximum number of immediate downstream peers. |
| `--peer-bytes-per-second <number>` | `65536` | Per-peer outbound bandwidth limit in bytes/s. |
| `--directory <URL>` | Unset | Optional station directory for discovery and Relay registration. Requires HTTPS except on localhost. |
| `--accept-uplink` | Disabled | Enables authenticated reverse Caster-to-Relay uplink mode. |

Defaults apply in the absence of command-line and environment variable overrides. See [Network Limits](NETWORK-LIMITS.md) for accepted ranges and fixed bounds.

Running without a valid invitation displays usage and exits. The host option must identify the endpoint reachable by downstream peers, not the HTTP directory address.

## Environment variables

| Environment variable | Default | Description |
|---|---|---|
| `OPENWAVE_RELAY_IDENTITY_PATH` | Unset | Overrides the persistent Relay publisher identity file location. Can be overridden by `--identity-path`. |

Shared [Logging Environment Variables](LOGGING.md) also apply.

## Identity and deployment

The independent publisher key is loaded or created when directory publication first becomes eligible. For container deployments, configure a persistent identity file using `--identity-path` or `OPENWAVE_RELAY_IDENTITY_PATH` on a private, writable volume. Preserve the identity across container replacements and restarts to retain registration ownership. Protect identity files and backups, as they contain private signing keys. The Relay never needs the Caster's private station key. A new publisher key cannot take over an old lease, which expires automatically.

```bash
docker volume create openwave-relay-data
docker run --rm --name openwave-relay \
  -p 43122:43122/udp \
  -v openwave-relay-data:/data \
  ghcr.io/stevenjdh/openwave-relay:main \
  --invite "openwave://join/PASTE-THE-FULL-LINK" --host relay.example.com
```

The `/data` mount must remain private and writable by the non-root container user. Configure the public UDP port and firewall as required. See [Local Container Testing](CONTAINER-LOCAL-TESTING.md) and the [Terraform Deployment Guide](../Terraform/README.md).
