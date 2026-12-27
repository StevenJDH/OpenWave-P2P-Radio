# Network Protocol

OpenWave P2P Radio uses signed origin media with independent UDP peer sessions. This reference describes implementation and trust boundaries. [Network Limits](../NETWORK-LIMITS.md) is the numerical reference, and [Networking and Security](../NETWORK-SECURITY.md) describes operational reachability and privacy.

## Origin identity and replay

Station identity derives from a canonical ECDSA P-256 public key. The SHA-256 fingerprint is the full lowercase hexadecimal digest of DER SubjectPublicKeyInfo, and the station GUID is the first 16 digest bytes interpreted in big-endian GUID order without modifying version bits. Invitations bind the ID to the public key. Private keys are stored as unencrypted PKCS#8 under restricted filesystem permissions. Only the origin signs audio and metadata.

A signed origin epoch identifies each broadcast session. `SequenceWindow` rejects duplicates and previously received frames within the bounded replay window. Parent changes do not reset this window. A strictly newer signature-verified epoch resets it, while older epochs are rejected. Highest observed epochs are not persisted across receiver process restarts. A clock-derived epoch is not an independent freshness challenge.

## Packet formats

The OpenWave audio packet (`OW`) has a maximum size of 1,200 bytes. Its fields, in order, are magic (2 bytes), wire discriminator (1), kind (1), signed audio flags (1), station GUID (16), big-endian sequence (4), timestamp (4, equal to sequence × 960), big-endian Opus length (2), signed session epoch (8), fixed-format P-256 ECDSA signature (64), and Opus payload (1–1,097). The total header is 103 bytes (39 bytes of fields followed by the 64-byte signature). Byte 4 identifies LIVE (0), RECAST (1), or RECAST standby (3). With the recording protection bit (`0x04`) set, these values become 4, 5, and 7, respectively. ECDSA/SHA-256 signs the header fields (excluding the signature itself) and the Opus payload. Audio is not encrypted.

![OpenWave audio packet (OW) fields, byte offsets, and signature coverage](../images/packet-audio.svg)

The current OpenWave peer control packet (`OC`) has a 37-byte base layout: magic (2), wire discriminator (1), command (1, one of `JOIN`, `ACCEPT`, `LEAVE`, `PING`, or `BUSY`), station GUID (16), depth (1), and session nonce (16). An optional upstream endpoint adds address width (1), IPv4/IPv6 address (4/16), and port (2), giving 44 or 56 bytes in total. `JOIN` includes a random nonce. `ACCEPT` and `BUSY` must echo it from the expected endpoint. `PING` and `LEAVE` are bound to the established session nonce. This mitigates blind off-path spoofing but does not cryptographically authenticate an ordinary peer. The join acknowledgement may include the parent's upstream endpoint as an alternative candidate.

![OpenWave peer control packet (OC) base and optional upstream endpoint fields with byte offsets](../images/packet-control.svg)

Both `OW` and `OC` require wire discriminator 1. Unsupported discriminators are rejected rather than downgraded. The discriminator is an internal framing field, not an application release number.

The OpenWave track metadata packet (`OM`) is independent of audio and control packets. It has magic `OM`, discriminator 1, kind 1 (track) or 2 (standby), station GUID (16 bytes), signed origin epoch (8), track metadata sequence (4), and separate two-byte UTF-8 lengths for title, artist, and album. The signed prefix is 38 bytes, followed by a 64-byte P-256 ECDSA signature, then strict UTF-8 fields: title (1–160 bytes), artist (0–120 bytes), and album (0–120 bytes). Its fixed header is 102 bytes, and the maximum datagram is 502 bytes. The shared P-256/SHA-256 origin signer signs the prefix and all payload bytes, excluding the signature itself. Tuner Relays and Relays forward the verified packet unchanged, including through reverse uplink. The origin repeats the current signed metadata about every eight seconds for newly connected peers. A separate bounded verification budget and metadata epoch/sequence replay rules protect against floods and stale or reordered metadata. Track metadata is not published to Discovery.

![OpenWave track metadata packet (OM) fields, byte offsets, and signature coverage](../images/packet-track-metadata.svg)

## LAN discovery and peer control

LAN multicast advertises the original station identity and current local endpoint using IPv4 multicast group `239.255.42.10` on UDP port `43121`. The receiver uses the datagram sender IP rather than trusting an advertised external address for LAN discovery. Only recent verified audio makes a relay eligible to advertise. LAN advertisements supply hints, not authenticated proof of reachability.

`RadioNode` associates JOIN acknowledgements with the expected endpoint and random nonce, and subsequent PING and LEAVE messages with the established session. A new nonce clears the previous child queue. JOIN admission and signature-verification budgets bound work before expensive processing. The library permits zero downstream connections for leaf peers, although application peer settings require at least one. Ordinary UDP control remains unencrypted and lacks full peer authentication.

## Upstream candidates and failover

`RadioNode` protects the primary invitation and connected parent from ordinary candidate eviction. Learned routes are bounded and expire from their last observation. Route priorities, cooldowns, and available-slot hints influence attempts. BUSY can refer an eligible rejected JOIN to another route, but each route still requires JOIN and signed audio verification. Self and downstream endpoints are excluded. New resolved candidates can wake the retry policy on the next maintenance tick without interrupting a connection round. Reannouncing known routes does not reset backoff.

DNS sources are retained separately from resolved routes. Eligible recovery rounds resolve a bounded rotating batch including the primary hostname, using the first IPv4 result. Resolution failure retains cached endpoints. Updated primary mappings may displace unprotected routes, while learned sources obey normal limits. Connected sessions do not run recovery DNS batches. DNS recovery does not renew or promote directory-ranked observations.

`DirectoryCandidateRefreshService` performs an initial lookup and uses a separate health-driven schedule for later samples. Healthy, searching, and failure intervals are listed in [Network Limits](../NETWORK-LIMITS.md#http-directory-candidate-discovery-and-publication). Loss of verified audio prompts an eligible lookup unless failure backoff applies. A successful lookup resets failure backoff. HTTP work is independent of UDP JOIN recovery and lease renewal. A Relay in reverse-uplink mode does not run an upstream directory worker. Candidate samples are capacity-weighted, not proof of available capacity or UDP reachability.

## Outbound congestion containment

`OutboundPeerQueue` owns one asynchronous sender per child on a shared UDP socket. It stores references to signed bytes, evicts the oldest queued frame, and discards frames exceeding the maximum age. Per-peer budgets count application payload. The shared aggregate bucket counts media plus IPv4/UDP framing for configured direct peers and one additional Caster stream. Control traffic, LAN/HTTP discovery, link-layer framing, and unrelated traffic are excluded. Exhaustion drops packets instead of delaying live audio or reducing encoder bitrate. Three consecutive socket send errors remove the child, whereas overflow alone does not disconnect it.

Adaptive admission samples local send errors and drops every two seconds, lowering admission to at most the connected count minus one, bounded at zero. Five clean samples restore `max(1, configured limit / 8)` slots at a time. Existing children remain connected, and the configured ceiling and media budget remain unchanged. Available slots equal the admission limit minus connected peers, floored at zero. Relays without recent verified audio report zero. `PeerStatus` exposes drop counts, send errors, admission, aggregate allowance, and aggregate drops.

This policy bounds local queues and send work rather than providing path feedback or an adaptive congestion window. OS send buffers, NIC queues, and actual delivery remain outside its bounds. A successful UDP send does not establish receipt. Independent tasks are not dedicated threads, and unicast fan-out sends a separate datagram to each peer.

## Reverse uplink and STUN

- The Relay pins exactly one station ID and ECDSA P-256 public key from `--invite`. For each sender endpoint it issues a fresh short-lived challenge (six seconds). The Caster signs the challenge together with the station ID, per-attempt session nonce, protocol version, and message kind. Only the expected identity can establish the upstream session.
- A Relay allows one active upstream Caster. Pre-authenticated HELLO traffic shares the existing 30/minute/source-IP JOIN rate limiter, with a global limit of 64 pending challenges. It sends at most a small, fixed-size response to a valid HELLO, without reflecting large packets.
- Every two seconds, the Caster signs a monotonic keepalive counter. The Relay replies with a matching acknowledgement. Missing Caster acknowledgements for eight seconds causes a reconnect. A silent Relay-side session expires after ten seconds. Signed CLOSE messages allow prompt disconnects. Repeated or old signed keepalives cannot extend a session.
- The audio forwarded over reverse uplink is the original Caster-signed `OW` datagram. The Relay independently verifies the datagram against the pinned station key and existing signed session epoch/sequence-window rules before forwarding to downstream peers using the bounded per-child queues. Caster-to-Relay audio has a separate eight-frame outbound queue and per-peer byte budget, while stale frames are dropped instead of increasing live latency.
- Not a secure tunnel: HELLO/CHALLENGE/READY and all media are unencrypted. The Relay's READY response is endpoint-/nonce-bound but not cryptographically authenticated to the Caster. An on-path attacker can still interfere with or observe sessions. No certificates, QUIC, DTLS, or authenticated server identity are introduced. Do not use for confidential broadcasts.
- A Relay's configured invitation is a trust pin, not a secret. Protect the Caster's PKCS#8 private key on disk. Do not run a reverse Relay for an arbitrary station ID without a verified public key. No multi-station multiplexing, aggregate egress quota, admission/payment system, or DDoS-resistant public radio distribution service is included.

STUN Binding responses are validated against the request transaction and expected message framing, including padded attributes and XOR-MAPPED-ADDRESS or MAPPED-ADDRESS. Only eligible public IPv4 mappings may override an advertised endpoint. Mapping discovery is not hole punching. The Desktop Caster's persistent STUN socket supports local port ownership, and the Tuner probes its own relay socket. LAN advertisement continues to use the local port.
