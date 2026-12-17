# Networking and Security

OpenWave P2P Radio uses IPv4 UDP peer-to-peer connections for audio. Discovery is optional and carries no audio traffic. Each Caster, Tuner Relay, or Relay serves a configurable number of immediate downstream peers, while a relay tree can reach a larger audience. [Network Limits](NETWORK-LIMITS.md) lists the supported settings and resource bounds.

## Connectivity

| Connection type | Requirements |
|---|---|
| Local network | A reachable LAN IPv4 address and permitted UDP traffic. LAN discovery uses multicast. |
| Direct internet | A public IPv4 address or appropriate NAT port forwarding and inbound firewall rules. |
| STUN-assisted | A configured STUN server discovers the observed public UDP mapping. Advertisement is optional, and mapping discovery alone does not establish reachability. |
| Reverse uplink | The Caster initiates outbound UDP to a configured reachable Relay, as described in [Reverse Uplink](REVERSE-UPLINK.md). |

The Caster normally listens on UDP 43120, while the Tuner Relay and Relay normally listen on UDP 43122. LAN discovery uses UDP 43121. The invitation must contain an endpoint reachable from the connecting peer. Forward custom external UDP ports to the corresponding local ports. Discovery HTTP or HTTPS addresses are separate from audio endpoints. Use direct invitations or LAN discovery when a directory is unavailable.

Carrier-grade NAT, restrictive firewalls, network isolation, and symmetric NAT can prevent direct connections. OpenWave P2P Radio does not implement automatic ICE/TURN or universal NAT traversal. The radio transport is IPv4 only. A STUN mapping or directory listing is not proof of inbound connectivity.

## Relaying and recovery

The Tuner relays automatically while receiving verified audio. The headless Relay extends the same tree without an audio device. Each Tuner Relay or Relay can advertise its endpoint on the LAN and optionally register it with Discovery under the original station identity. Publication by either relay role requires recent verified audio and an eligible advertised address. Offline playback has no network traffic.

Known endpoints, LAN results, saved alternatives, and eligible directory samples provide upstream candidates. A lost or stalled parent triggers automatic recovery, with retries continuing at a reduced cadence during prolonged outages. DNS hostnames can be resolved again during recovery. In normal upstream mode, the Relay uses directory candidates when configured, whereas the Tuner uses the directory chosen when joining a successful directory result. In reverse-uplink mode, the Relay waits for the Caster instead of searching upstream. Candidate queries and publication are independent, and a directory outage does not interrupt an established stream. Brief audio gaps can occur during failover.

Admission uses per-peer and aggregate media budgets, bounded queues, and available-slot hints. Existing peers remain connected when local send pressure reduces new admissions. A successful UDP send does not prove delivery, and local budgets are not path congestion control. Plan conservative capacity and leave network headroom using the [Capacity Estimator](CAPACITY-ESTIMATOR.md).

## Identity and privacy

Invitations contain a station ID, public verification key, and endpoint. Signed audio and origin metadata protect integrity against modification and key substitution. A display name, valid signature, or directory listing does not establish the real-world identity of the Caster. Confirm the public key through a trusted invitation. Station identity persists across restarts, while regeneration replaces the key and invalidates earlier invitations.

Tuner Relays and Relays own their directory leases independently and never receive the origin private key. Identity files contain unencrypted private keys protected by filesystem permissions. Keep backups private and avoid placing keys in shared settings, logs, or invitations. An invitation is shareable connection information, not a secret credential. Anyone with a reachable public station invitation can listen to, record, and retransmit its audio.

Audio and peer-control traffic are unencrypted. Ordinary peer controls are endpoint- and nonce-bound but do not cryptographically authenticate every peer. Reverse uplink authenticates the Caster to the Relay, not the Relay to the Caster. P2P participants can see peer IP addresses, and forwarding consumes upload bandwidth. OpenWave P2P Radio is not suitable for confidential broadcasts or critical communications.

## Public operation

Public deployments require secure HTTP ingress, rate limits, access controls, protected identity storage, and appropriate logging and privacy policies. See [Discovery Hosting](DISCOVERY.md#public-hosting-and-trusted-proxies). Application resource bounds are not a guarantee against denial of service or a certification of production readiness. Operators must obtain appropriate recording and broadcast rights. Developer security boundaries and remaining release requirements are documented in [Network Protocol](technical/NETWORK-PROTOCOL.md) and [Validation](technical/VALIDATION.md).
