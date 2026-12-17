# Capacity Estimator

The capacity estimator in OpenWave P2P Radio helps plan direct downstream capacity for the next Caster or Tuner session using an independently measured upload speed. It previews both the estimated audio upload and the sustained aggregate media budget associated with the recommended peer limit. It does not perform a speed test or send anything to a measurement service.

## Accessing the estimator

- Caster → Broadcast options → Capacity estimator before LIVE or RECAST.
- Tuner → Peer relaying → Relay options → Capacity estimator before joining.

The estimator inputs are independent for the two roles. The full list of supported defaults, ranges, and fixed planning values is in [Network Limits](NETWORK-LIMITS.md#capacity-estimator-defaults-and-ranges).

## Input parameters

| Input | Meaning |
|---|---|
| Measured upload speed (Mbps) | Enter an independently measured upload rate. The initial 100 Mbps is an example, not a measurement. |
| Maximum upload allocation | Portion of the measured upload speed to allocate to downstream media. Leave headroom for other traffic and fluctuating link capacity. |
| Proposed application safety limit | Upper bound on the recommended downstream peer count, even when the bandwidth calculation permits more. |
| Reserve one stream for reverse uplink | Caster only: includes one additional stream in the upload capacity calculation and estimated audio upload. |

## Understanding the metrics

The aggregate media budget is a sustained runtime limit derived from the recommended peer limit, whereas the estimated audio upload is nominal audio traffic with all recommended peers connected (and the selected reverse-uplink reservation). The two values are not expected to match.

| Metric | Meaning |
|---|---|
| Recommended peer limit | Number of immediate downstream peers recommended after applying both bandwidth and safety constraints. |
| Allocated bandwidth | Upload bandwidth selected for planning, in Mbps. |
| Bandwidth-based capacity | Estimated number of direct downstream peers supported by the allocation before applying the proposed safety limit. |
| Aggregate media budget | Sustained shared outgoing media limit for the next session if the recommendation is applied. Includes IPv4/UDP framing and signed metadata but excludes control messages and unrelated traffic. |
| Estimated audio upload | Nominal upload of audio packets, including signed protocol and IPv4/UDP headers, for the recommended peer count and any selected reverse-uplink reservation. Actual usage varies. |

Both peer-count metrics count direct downstream connections, not the station's entire audience. An invalid input produces no estimate. A valid input with no room for direct peers cannot be applied, so the aggregate media budget is unavailable.

## Bandwidth calculations

At the nominal Opus target of 48 kbit/s and 50 packets/s, the signed 103-byte header adds 41.2 kbit/s and the 28-byte IPv4/UDP header adds 11.2 kbit/s per stream. Nominal IPv4 audio upload is therefore 100.4 kbit/s per stream (89.2 kbit/s or about 10.9 KiB/s of UDP application payload). The conservative 128 kbit/s planning allowance provides headroom for variation and overhead.

![Nominal per-stream audio bandwidth compared with the conservative planning allowance](images/stream-bandwidth.svg)

Let `U` be the measured upload speed in Mbps, `A` the selected allocation percentage, `L` the proposed peer ceiling, `R` one when the Caster reservation is checked (zero otherwise), and `C` one for Caster (zero for Tuner).

| Metric | Calculation |
|---|---|
| Allocated bandwidth (Mbps) | `U × A / 100` |
| Bandwidth-based capacity (peers) | `max(0, floor(allocated Mbps × 1000 / 128) − R)` |
| Recommended peer limit (peers) | `min(bandwidth-based capacity, L)` |
| Aggregate media budget (Mbps) | `(recommended peers + C) × 128 / 1000`, if the recommendation is applicable |
| Estimated audio upload (Mbps) | `(recommended peers + R) × 100.4 / 1000` |

Mbps and kbps are decimal bit-rate units (1 Mbps = 1,000 kbps). The aggregate budget is derived from the same networking-layer calculation used at runtime. See [Outbound Congestion](technical/NETWORK-PROTOCOL.md#outbound-congestion-containment) for enforcement details.

## Reverse-uplink reservation

The Caster checkbox affects planning, not the reverse-uplink connection or the runtime budget formula. Select it when reverse uplink is configured. With the checkbox selected, one stream is subtracted from the bandwidth-based direct capacity and included in estimated audio upload. The Caster's aggregate media budget always includes one extra stream allowance, whether reverse uplink is active or inactive and whether the checkbox is selected.

If the checkbox is unchecked, the aggregate media budget may exceed the allocated bandwidth by up to 0.128 Mbps. This is expected: the allocation is a planning target, not a runtime limit. The Tuner has no reverse-uplink reservation or extra aggregate allowance. See [Reverse Uplink](REVERSE-UPLINK.md) for the Caster-to-Relay connection mode.

## Example calculations

With the initial 100 Mbps upload speed, 25% allocation, and ceiling of 128, the allocated bandwidth is 25 Mbps. The results are:

| Metric | Tuner | Caster, unchecked | Caster, checked |
|---|---:|---:|---:|
| Recommended peer limit | 128 | 128 | 128 |
| Allocated bandwidth (Mbps) | 25 | 25 | 25 |
| Bandwidth-based capacity (peers) | 195 | 195 | 194 |
| Aggregate media budget (Mbps) | 16.384 | 16.512 | 16.512 |
| Estimated audio upload (Mbps) | 12.851 | 12.851 | 12.952 |

At 128 direct peers, the Caster or Tuner sends about 6,400 audio packets/s at the nominal frame rate, excluding the reverse-uplink stream and metadata. The ceiling limits the recommendation in all three cases.

With a measured upload of 1.024 Mbps and a 25% allocation, the Caster has only 0.256 Mbps allocated. The reverse-uplink reservation now reduces the recommended peer count:

| Metric | Caster, unchecked | Caster, checked |
|---|---:|---:|
| Recommended peer limit | 2 | 1 |
| Allocated bandwidth (Mbps) | 0.256 | 0.256 |
| Bandwidth-based capacity (peers) | 2 | 1 |
| Aggregate media budget (Mbps) | 0.384 | 0.256 |
| Estimated audio upload (Mbps) | 0.201 | 0.201 |

## Applying the recommended peer limit

Select Use recommended peer limit to copy a valid positive recommendation into Maximum downstream peers. The next session derives its aggregate media budget from that setting. Invalid inputs and zero recommendations cannot change the configured peer limit. Calculating or changing an estimate alone does not apply anything, and an active session is not modified.

Only the applied peer limit is persisted, as part of the role's normal settings. The estimator's planning inputs are not saved. Manual peer-limit settings remain editable before a session. The estimator does not configure an independent Mbps cap or change per-peer budgets or audio quality. See [Desktop Settings](OPENWAVE-P2P-RADIO.md#settings-and-identity).

## Limitations

The estimate is not a guarantee of internet reachability or performance. Actual Opus packet sizes, metadata, control traffic, other host traffic, CPU load, and network conditions affect sustainable capacity. The configured 128-peer ceiling is not a measured throughput guarantee. Test higher loads before production use. A relay tree can serve more listeners than the direct downstream limit.
