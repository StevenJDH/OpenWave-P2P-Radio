# Local Container Testing

The GHCR images for Discovery, Caster, and Relay support Linux AMD64 and ARM64. Docker selects the matching architecture from the multi-platform tag. The repository's [docker-compose.yaml](../docker-compose.yaml) runs Discovery, an optional Relay, and an optional local STUN server on the local host, while the desktop application runs outside the containers. Configuration is kept in Compose rather than a separate `.env` file.

## Image tags

| Release mode | Example tags for each image |
|---|---|
| Artifacts only | `main`, `main-sha-abc1234` |
| Stable release | `latest`, `0.1.0.26111`, `sha-abc1234` |
| Preview release | `latest-preview`, `0.1.0.26111-preview`, `sha-abc1234-preview` |

The registry publishes images in all three modes. Branch tags move with artifacts-only builds, while stable and preview channels remain separate. Every base tag also has `-amd64` and `-arm64` aliases for explicit platform selection. Prefer matching versions or commit-specific tags when pairing services. If the packages are private, authenticate to GHCR using an authorized account or token rather than embedding credentials in Compose.

## Compose services

| Service | Image | Host address | Starts by default |
|---|---|---|---|
| Discovery | `ghcr.io/stevenjdh/openwave-discovery:latest` | `127.0.0.1:5080` (container TCP 8080) | Yes |
| Relay | `ghcr.io/stevenjdh/openwave-relay:latest` | `127.0.0.1:43122/udp` | No, `relay` profile |
| Coturn | `coturn/coturn:4.18.0-alpine` | `127.0.0.1:3478/udp` | No, `stun` profile |

Install Docker with the Compose plugin and select available, matching image tags in the root Compose file. Start Discovery:

```bash
docker compose config
docker compose pull discovery
docker compose up -d discovery
curl http://127.0.0.1:5080/health
```

Configure station registration and Discover browsing in the desktop application to use `http://127.0.0.1:5080`. Start a broadcast with registration enabled. Discovery should return an active listing from `/stations`.

## Relay and Desktop

Start a broadcast in the desktop application and copy its complete invitation. An invitation using `127.0.0.1` must use `host.docker.internal` instead when supplied to the Relay container, while retaining the original station ID, public key, and UDP port. The Compose host-gateway mapping enables this address on Linux Docker Engine. The host firewall must allow traffic on the Caster's UDP port.

Replace `PASTE_BROADCASTER_INVITE_HERE` in Compose with the invitation and start the Relay profile:

```bash
docker compose --profile relay pull
docker compose --profile relay up -d
docker compose logs -f relay
```

Use the separate Relay invitation from its logs in a Tuner on the Docker host. The Relay in Compose advertises the host loopback address, so that invitation is not suitable for remote peers. The example uses LAN advertisement and direct relaying, not Relay directory registration. A container's loopback address refers to that container, and an internal Compose hostname is not a public HTTPS directory address. See [Discovery](DISCOVERY.md) for public ingress configuration.

## Local STUN diagnostics

Start the optional STUN-only service with `docker compose --profile stun up -d coturn`. Set `OPENWAVE_STUN_HOST=127.0.0.1` and `OPENWAVE_STUN_PORT=3478` before starting the desktop application or the headless Caster on the host. Leave `OPENWAVE_STUN_ADVERTISE` unset. A loopback or Docker-network mapping is not a publicly reachable endpoint. This service does not provide TURN allocations or forward audio.

## Management

```bash
docker compose logs -f discovery
docker compose --profile relay up -d --force-recreate
docker compose --profile relay --profile stun down
```

For standalone Caster or Relay containers and persistent data volumes, see their [Caster](HEADLESS-CASTER.md) and [Relay](HEADLESS-RELAY.md) guides. The [Terraform Guide](../Terraform/README.md) covers AWS deployment. Local development image builds and release checks belong to [Validation](technical/VALIDATION.md).
