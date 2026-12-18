# Documentation

OpenWave P2P Radio includes a graphical Caster and Tuner, a headless Caster, a headless Relay, and an optional station directory. Application guides cover installation, operation, and configuration. Shared references describe topics common to multiple applications.

## Application guides

| Guide | Contents |
|---|---|
| [OpenWave P2P Radio](OPENWAVE-P2P-RADIO.md) | Desktop broadcasting, listening, station sharing, settings, and configuration |
| [OpenWave Caster](HEADLESS-CASTER.md) | Headless file broadcasting, command-line options, and persistent identity |
| [OpenWave Relay](HEADLESS-RELAY.md) | Headless relaying, configuration, and upstream modes |
| [OpenWave Discovery](DISCOVERY.md) | Directory hosting, registration limits, trusted proxies, and configuration |

## Shared references

| Guide | Contents |
|---|---|
| [Terminology](TERMINOLOGY.md) | Application names, network roles, and directory publication |
| [Audio Files and Recording](AUDIO-FILE-FORMATS.md) | Playback, playlists, recording formats, FFmpeg, and recovery |
| [Microphone Processing](MICROPHONE-AUDIO-PROCESSING.md) | Noise suppression, gain, and gate controls |
| [Network Limits](NETWORK-LIMITS.md) | Configurable resources and fixed protocol bounds |
| [Capacity Estimator](CAPACITY-ESTIMATOR.md) | Planning downstream bandwidth and peer limits |
| [Networking and Security](NETWORK-SECURITY.md) | Connectivity, failover, privacy, and trust |
| [Reverse Uplink](REVERSE-UPLINK.md) | Connecting a Caster behind NAT to a reachable Relay |
| [Logging](LOGGING.md) | Headless console events, categories, and filtering |
| [Local Container Testing](CONTAINER-LOCAL-TESTING.md) | Docker images, Compose, and local operation |
| [Terraform Deployment](../Terraform/README.md) | AWS infrastructure and service administration |

Developer documentation, API details, build procedures, and validation scenarios are indexed in [Technical Documentation](technical/README.md).

AWS deployment guides, operational references, backup and restoration procedures, and troubleshooting information are indexed in [Terraform Documentation](../Terraform/docs/README.md).
