# Network Limits and Defaults

This reference lists configurable resources and fixed limits for the desktop application, headless Caster, Relay, and Discovery. Fixed limits are not runtime settings. Developer implementation details are in [Network Protocol](technical/NETWORK-PROTOCOL.md).

## Operator-configurable node resources

| Application / role | Setting | Default | Accepted range | Unit | Configuration |
|---|---|---:|---|---|---|
| Desktop Caster | Direct downstream peer limit | 3 | 1–128 | peers | Caster → Broadcast options |
| Desktop Caster | Per-peer outbound bandwidth | 64 | 16–1024 | KiB/s | Caster → Broadcast options |
| Tuner Relay | Direct downstream peer limit | 3 | 1–128 | peers | Tuner → Peer relaying → Relay options |
| Tuner Relay | Per-peer outbound bandwidth | 64 | 16–1024 | KiB/s | Tuner → Peer relaying → Relay options |
| Headless Caster | Direct downstream peer limit | 3 | 1–128 | peers | `--max-children` |
| Headless Caster | Per-peer outbound bandwidth | 65536 | 16384–1048576 | bytes/s | `--peer-bytes-per-second` |
| Headless Caster | Local listening port | 43120 | 0–65535 | UDP port | `--port` |
| Headless Relay | Direct downstream peer limit | 5 | 1–128 | peers | `--max-children` |
| Headless Relay | Per-peer outbound bandwidth | 65536 | 16384–1048576 | bytes/s | `--peer-bytes-per-second` |
| Headless Relay | Local listening port | 43122 | 0–65535 | UDP port | `--port` |

One KiB equals 1024 bytes. Desktop accepts whole KiB/s, while headless command-line flags use bytes/s. The direct peer limit counts immediate downstream connections, not the entire relay tree. Per-peer budgets count UDP application payload, not the audio encoding bitrate. Invalid persisted numeric values use their defaults, while out-of-range headless options fail validation. See [Desktop Settings](OPENWAVE-P2P-RADIO.md#settings-and-identity) and [Outbound Congestion](technical/NETWORK-PROTOCOL.md#outbound-congestion-containment).

## Capacity estimator defaults and ranges

The estimator is available in the Caster's Broadcast options and the Tuner's Relay options. Its inputs are planning values, not independently enforced limits.

| Setting | Default / value | Range / policy | Unit |
|---|---:|---|---|
| Measured upload speed | 100 | Greater than 0, up to 1,000,000 (editor permits 0, but 0 is invalid for calculation) | Mbps |
| Maximum upload allocation | 25 | 5–90 in slider increments of 5 | % |
| Proposed application safety limit | 128 | 1–128 in whole numbers | peers |
| Reserve one stream for reverse uplink | Disabled | Optional. Caster only | Boolean |
| Reverse-uplink planning reservation | 1 | Fixed when selected | stream |
| Conservative planning allowance | 128 | Fixed at 16,000 bytes/s | kbps/stream |
| Nominal IPv4 audio upload | 100.4 | Calculated from nominal bitrate, packet rate, and headers | kbps/stream |

The initial 100 Mbps is an example, not a measured connection speed. See [Capacity Estimator](CAPACITY-ESTIMATOR.md) for usage, calculations, and interpretation of the results.

## Ports, LAN and NAT connectivity

| Setting | Default | Range / bound | Unit | Configuration / meaning |
|---|---:|---|---|---|
| Desktop Caster local UDP port | 43120 | Fixed | UDP port | Fixed Caster bind |
| Tuner preferred local UDP port | 43122 | Fixed preference with automatic fallback | UDP port | Preferred relay bind or an OS-assigned port on bind conflict |
| Headless Relay local UDP port | 43122 | 0–65535 | UDP port | `--port`, where 0 asks the OS to assign a port |
| Advertised endpoint port | Local listening port | 1–65535 | port | `Host in invitation link` in Station or under `Relay options` in Tuner (`host[:port]`), or an eligible public STUN mapping |
| LAN multicast port | 43121 | Fixed | UDP port | Multicast discovery |
| LAN advertisement interval | 2 | Fixed | s | When advertisement is eligible |
| LAN scan duration (Desktop) | 8 | Fixed | s | Discover / LAN scan |
| LAN advertisement payload | 1400 | Maximum | bytes | Receiver ignores oversized datagrams |
| STUN server port | 3478 | 1–65535 | UDP port | `OPENWAVE_STUN_PORT` |
| Reverse-uplink target port | 43122 | 1–65535 | UDP port | `OPENWAVE_REVERSE_UPLINK_PORT` (Caster) |
| Idle / live Caster STUN refresh | 30 | Fixed | s | Persistent STUN socket |
| Cached Caster STUN mapping lifetime | 120 | Fixed | s | Last verified mapping |
| Caster contested-port retry | 10 | Fixed | s | Checks only after a bind conflict |

An advertised port is an external endpoint coordinate, not a local bind setting. LAN announcements use the actual local listening port. See [Desktop Settings](OPENWAVE-P2P-RADIO.md#settings-and-identity), [Relaying and Recovery](NETWORK-SECURITY.md#relaying-and-recovery) and [Reverse Uplink](REVERSE-UPLINK.md).

## Outbound queues and bandwidth protection

| Protection | Default / limit | Range / policy | Unit | Scope |
|---|---:|---|---|---|
| Direct downstream children | 128 | Hard maximum | peers | Per node |
| Outbound queue capacity | 8 | Fixed, evicting the oldest packet when full | queued packets | Per child or reverse uplink |
| Maximum queued packet age | 250 | Fixed | ms | Drop stale packets |
| Outbound token burst | 2 × configured bytes/s | Fixed multiplier, with a default of 131072 bytes (128 KiB) | bytes | Per queue |
| Consecutive send errors before removal | 3 | Fixed | socket errors | Per downstream sender |
| Additional in-flight packet | 1 | Maximum outside the queue | packet | Per child or reverse uplink |
| Aggregate media allowance per stream | 16000 | Fixed at 128 kbit/s | bytes/s | Per configured downstream slot |
| Additional Caster aggregate allowance | 1 | Fixed and independent of reverse-uplink activity | stream | Per Caster |
| Sustained aggregate media budget | 16000 × stream allowance count | Configured peers + 1 for Caster, or configured peers for Tuner/Relay | bytes/s | Shared across outgoing audio and signed metadata |
| Aggregate token burst | 2 × aggregate bytes/s | Fixed multiplier | bytes | Per node |
| IPv4/UDP framing charge | 28 | Fixed per outgoing datagram | bytes | Aggregate budget |
| Adaptive admission sampling interval | 2 | Fixed | s | Per node |
| Admission limit under pressure | min(current limit, max(0, connected children − 1)) | No eviction of existing peers | peers | Per node |
| Admission recovery samples | 5 | Consecutive clean samples (about 10 s) | samples | Per node |
| Admission recovery step | max(1, floor(configured limit / 8)) | Capped at configured limit | peers | Per node |
| Advertised available slots | max(0, admission limit − connected children) | 0–128, with zero for relays without recent verified audio | peers | Per node |

The per-peer budget counts UDP application payload. The aggregate budget also counts IPv4/UDP framing, but excludes control messages, LAN/HTTP discovery, link-layer framing, and unrelated traffic. For example, 128 configured downstream peers give 16.384 Mbps for the Tuner or Relay, or 16.512 Mbps for the Caster. These are sustained application-level allowances, not measured link capacity or hard caps on all host traffic. See [Outbound Congestion](technical/NETWORK-PROTOCOL.md#outbound-congestion-containment).

## UDP admission and verification

| Protection | Default / limit | Range / policy | Unit | Scope |
|---|---:|---|---|---|
| JOIN requests | 30 | Fixed per minute window | requests/IP/min | Per node, with shared admission for reverse handshakes |
| JOIN tracking reset threshold | 2048 | Clear when count exceeds threshold before next admission | IP addresses | Per node, without a hard anti-DDoS guarantee |
| Audio verification refill | 120 | Fixed | verifications/s | Per node |
| Audio verification token capacity | 240 | Fixed | tokens | Per node |
| Station descriptor verification refill | 2 | Fixed | verifications/s | Separate budget |
| Station descriptor token capacity | 4 | Fixed | tokens | Separate budget |
| Track metadata verification refill | 4 | Fixed | verifications/s | Separate budget |
| Track metadata token capacity | 8 | Fixed | tokens | Separate budget |
| Pending reverse-uplink challenges | 64 | Fixed maximum | challenges | Per accepting Relay |
| Reverse challenge lifetime | 6 | Fixed | s | Pending challenge |
| Active reverse uplink | 1 | Fixed maximum | session | Per Caster / accepting Relay |
| Reverse session inactivity | 10 | Fixed | s | Relay timeout |
| Reverse uplink heartbeat | 2 | Fixed | s | Caster keepalive |
| Reverse uplink ACK inactivity | 8 | Fixed | s | Caster reconnect |

Each signature verification budget is independent. These are application-level resource bounds, not sender authentication or a DDoS capacity guarantee. See [Network Security](NETWORK-SECURITY.md) and [Reverse Uplink](REVERSE-UPLINK.md).

## Candidate cache and UDP recovery

| Setting | Default / limit | Range / policy | Unit |
|---|---:|---|---|
| Upstream candidate cache | 64 | Hard maximum, including primary and parent | endpoints/node |
| Learned candidate lifetime | 300 | Fixed, since last observation | s |
| Primary invitation | 1 selected endpoint | Retained for session and protected from capacity eviction | endpoint |
| Current parent | 1 | Protected while connected, and the TTL restarts when released | endpoint |
| Explicit LAN / saved alternatives | Within 64 total | Session-retained unless displaced by a higher priority | endpoints |
| Failed candidate cooldown | 5 | Fixed, sorting after non-cooled candidates | s |
| Lost parent cooldown | 15 | Fixed, sorting after non-cooled candidates | s |
| JOIN ACK wait | 2 | Fixed per attempt | s |
| Network maintenance / PING interval | 2 | Fixed | s |
| Remembered upstream DNS sources | 64 | Separate bound, with protected primary/retained sources | hostname/port pairs/node |
| Learned DNS source lifetime | 300 | Since last discovery or explicit addition | s |
| Recovery DNS batch size | 8 | Maximum concurrent resolutions per due batch | hostname/port pairs |
| Recovery DNS batch interval | 10 | Minimum between batch starts and only in eligible recovery rounds | s |
| Upstream DNS resolution deadline | 3 | Initial hostname lookup or entire recovery batch | s |
| Verified audio freshness / upstream stall | 9 | Fixed | s |
| Downstream child inactivity | 16 | Fixed | s |
| Fast UDP recovery period | 30 | Fixed | s |
| Fast retry delay | 2 | Nominal, jitter ±10% | s |
| Extended-outage retry delays | 4, 8, 16, 30 | Nominal, jitter ±10%, capped at 30 | s |
| UDP retry delay ceiling | 30 | Hard scheduled maximum | s |
| BUSY referral count | 1 | Maximum per eligible rejected JOIN | endpoint |
| Directory referral freshness | 120 | Since observation for non-full directory entries | s |

Retry delays are measured after a completed connection round. Actual reconnect time also includes per-peer attempts and maintenance scheduling. See [Upstream Candidates](technical/NETWORK-PROTOCOL.md#upstream-candidates-and-failover).

## HTTP directory candidate discovery and publication

| Setting | Default / limit | Range / policy | Unit |
|---|---:|---|---|
| Candidate sample size | 64 | Hard maximum, limited to one station-scoped GET | endpoints |
| Candidate lookup at startup | Immediate | One initial lookup | event |
| Healthy lookup interval | 60 | 54–66 with ±10% jitter | s |
| Searching lookup interval | 12 | 10.8–13.2 with ±10% jitter | s |
| Failure backoff | 12, 24, 48, 96, 120 | Jittered, with a ceiling of 120 (108–120 at cap) | s |
| Health scheduling poll | 1 | Fixed | s |
| Candidate query deadline | 10 | Fixed for complete lookup and resolution | s |
| Directory registration refresh | 12 | Fixed and independent of lookup | s |
| Directory lease expiry | 42 | Fixed, since last accepted refresh | s |
| Directory challenge lifetime | 15 | Fixed, single use | s |
| Conflict retry | 1 | One fresh challenge retry per mutation | retry |
| Best-effort withdrawal deadline | 3 | Fixed | s |
| Directory lease / challenge cleanup | 2 | Fixed sweep interval | s |
| Advertised available slots | Unknown when omitted or null | 0–128 or unknown | peers |

The query and registration schedules are independent. At nominal intervals, a healthy querying node performs about one candidate GET per minute, and an active publisher performs about five registration POSTs per minute plus startup challenges and retries. See [Relaying and Recovery](NETWORK-SECURITY.md#relaying-and-recovery) and [Publisher Ownership](technical/DISCOVERY-API.md).

## Directory browsing and identity lookups

| Setting | Default / limit | Policy | Unit |
|---|---:|---|---|
| Raw listing page | 256 | Maximum per request | leases |
| Grouped browse page | 50 | Maximum per request | station groups |
| Grouped browse page number | 1–1,000,000 | Positive ASCII decimal | page |
| Grouped search text | 256 | Maximum, rejecting control characters | UTF-16 code units |
| Grouped endpoint listings | 32 | Maximum per group, indicating truncation | listings |
| Exact multi-station lookup | 16 | Distinct fingerprints per request | identities |
| Concurrent grouped reads | 2 | Shared limit, returning HTTP 429 when busy | requests |
| Grouped client response buffer | 8 | Maximum per response | MiB |
| Grouped client deadline | 10 | Complete HTTP response | s |
| Desktop directory batch | 50 | One explicit or debounced request | station groups |
| Desktop directory cache | 200 | Four batches maximum per search | station groups |
| Desktop directory search debounce | 400 | Cancel superseded searches | ms |

## Discovery registration admission and capacity

All rows in this table and the next query admission table are positive integer environment variables with prefix `OPENWAVE_DISCOVERY_`, loaded at startup. The inclusive permitted range is 1–1,000,000. Invalid values fail startup. Values are per Discovery process, not per station. Publishers sharing an effective client IP also share its registration request quota.

| Variable suffix | Default | Range | Unit | Scope |
|---|---:|---|---|---|
| `CLIENT_PER_MINUTE` | 120 | 1–1,000,000 | requests/IP/min | Both registration POST routes |
| `PUBLISHER_PER_MINUTE` | 120 | 1–1,000,000 | mutations/publisher/min | Authenticated publisher writes |
| `GLOBAL_PER_MINUTE` | 12000 | 1–1,000,000 | requests/min | Both POST routes globally |
| `MAX_CLIENTS` | 20000 | 1–1,000,000 | IP buckets | Registration admission tracking |
| `MAX_PUBLISHERS` | 20000 | 1–1,000,000 | publisher buckets | Authenticated mutation tracking |
| `MAX_ENTRIES` | 10000 | 1–1,000,000 | leases | All active registrations |
| `MAX_CHALLENGES` | 20000 | 1–1,000,000 | challenges | Outstanding directory tokens |
| `MAX_ENTRIES_PER_PUBLISHER` | 64 | 1–1,000,000 | leases/publisher | Active registrations |

## Discovery query admission

| Variable suffix | Default | Range | Unit | Scope |
|---|---:|---|---|---|
| `QUERY_CLIENT_PER_MINUTE` | 120 | 1–1,000,000 | queries/IP/min | All directory read routes |
| `QUERY_GLOBAL_PER_MINUTE` | 12000 | 1–1,000,000 | queries/min | All directory read routes globally |
| `MAX_QUERY_CLIENTS` | 20000 | 1–1,000,000 | IP buckets | Independent read admission tracking |

Both registration and query admission use the following fixed timing bounds:

| Setting | Value | Policy | Unit |
|---|---:|---|---|
| Admission counter window | 60 | Fixed window with lazy expiry | s |
| Admission tracking cleanup interval | 15 | Fixed | s |

Query quotas are independent of registration quotas. The health endpoint is exempt. Both use the effective client IP after trusted-proxy forwarding, or the socket peer otherwise. For example, 12,000 registration POSTs/min divided by five steady refreshes/min gives a theoretical 2,400 renewing publishers before initial challenges, retries, withdrawals, and effective-client limits. Quotas and storage bounds are not measured concurrency, query latency, or throughput guarantees. See [Publisher Ownership](technical/DISCOVERY-API.md), [Trusted Proxies](DISCOVERY.md#public-hosting-and-trusted-proxies), and [Discovery Logging](LOGGING.md#discovery).

## Local playlist monitoring and playback

| Setting | Default / limit | Policy | Unit |
|---|---:|---|---|
| Playlist entries | 10000 | Maximum | tracks |
| Folder notification debounce | 500 | Coalesced changes | ms |
| Uncertain-volume / watcher fallback | 5 | Polling interval | s |
| Recent file-write quiet period | 1 | Best-effort preparation | s |
| Extended preparation standby | 1 | Since last emitted frame | s |
| FFmpeg availability check | 4 | Deadline | s |
| Decoder frame / exit wait | 8 | Deadline | s |

See [Folder Updates and Standby](AUDIO-FILE-FORMATS.md#folder-updates-and-standby) for queue behavior, monitoring fallback, and standby.

## Directory, discovery and wire bounds

| Setting | Default / limit | Range / policy | Unit |
|---|---:|---|---|
| Kestrel request body | 8192 | Fixed maximum | bytes (8 KiB) |
| Listing API page size | 256 | 1–256 per request (`limit`) | entries/page |
| Directory client pagination ceiling | 1024 | Fixed maximum per complete lookup | pages |
| Directory query cursor | 162 | Exact canonical lease key, or omitted/empty | characters |
| Station fingerprint filter | 64 | Exact lowercase hexadecimal SHA-256, or omitted | characters |
| Desktop Discover page size | 25 | 10, 25, 50 | displayed stations/page |
| Explicit trusted proxy configuration | 64 | 1–64 nonempty entries if set | IPs/CIDRs |
| Forwarded client hop | 1 | Fixed | hop |
| Security rejection log throttle | 10 | At most one event per status/reason per interval | s |
| Station or Relay display name | 80 | 1–80, with longer headless names truncated | characters |
| Advertised IPv4/DNS host | 253 | 1–253 | characters |
| Audio wire datagram | 1200 | Maximum | bytes |
| Audio wire header | 103 | Fixed | bytes |
| Maximum audio payload | 1097 | 1200 minus header | bytes |
| Audio frame | 960 | Fixed at 48 kHz mono (20 ms) | samples |
| Nominal stream frame rate | 50 | Fixed frame cadence | frames/s |
| Audio encoder target | 48 | Default | kbit/s |
| Signed station descriptor datagram | 1200 | Maximum | bytes |
| Track metadata title | 160 | Maximum | UTF-8 bytes |
| Track metadata artist / album | 120 each | Maximum | UTF-8 bytes |
| Track metadata datagram | 502 | 102-byte header + bounded fields | bytes |
| Origin replay window | 64 | Fixed | sequence positions |
| Origin / publisher signature | 64 | Fixed P-256 IEEE P1363 (86 base64url characters) | bytes |
| Station ID | 128 | Fixed, derived from SHA-256 public-key fingerprint | bits |
| Directory challenge nonce | 256 | Fixed, random | bits |

Wire bounds, signature algorithm, and identity semantics are fixed protocol constraints, not runtime operator controls. See [Network Security](NETWORK-SECURITY.md), [Reverse Uplink](REVERSE-UPLINK.md), [Station Discovery](OPENWAVE-P2P-RADIO.md#finding-and-saving-stations) and [Publisher Ownership](technical/DISCOVERY-API.md).
