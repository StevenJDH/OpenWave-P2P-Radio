# OpenWave Discovery

OpenWave Discovery (`openwave-discovery`) is an optional lightweight HTTP directory for discovering stations and their Caster, Tuner Relay, and Relay endpoints. Discovery holds signed publisher-owned registrations in memory and never routes radio audio. An active publisher refreshes its lease every 12 seconds. Unrenewed registrations expire after 42 seconds, and a service restart clears all listings. Established UDP connections continue without Discovery, although new station discovery or recovery may be affected.

## Running

```bash
./openwave-discovery --urls http://127.0.0.1:5080
```

`GET /health` returns `ok`. `GET /stations` lists active endpoints. For a local-only deployment, use `http://127.0.0.1:5080` in the desktop application's station registration and Discover browse fields. Remote directory URLs require HTTPS. The [Container Guide](CONTAINER-LOCAL-TESTING.md) provides a local Docker example, and the [Terraform Guide](../Terraform/README.md) covers AWS deployment. For API integration, see the [Discovery API](technical/DISCOVERY-API.md) and [OpenAPI contract](openapi/openapi.yaml).

A directory listing does not prove that the advertised UDP endpoint is reachable. A local directory may accept private addresses, whereas OpenWave P2P Radio clients only publish eligible public endpoints to a directory recognized as public. A Relay can register through a local HTTP directory while advertising a separate public UDP endpoint.

## Command-line flags

| Flag | Description |
|---|---|
| `--urls <URL>` | HTTP listening address and port. Supports multiple semicolon-separated URLs. |

ASP.NET Core hosting configuration also applies. The container's HTTP port is 8080 by default.

## Environment variables

| Environment variable | Default | Description |
|---|---|---|
| `ASPNETCORE_URLS` | Unset | ASP.NET Core listening URLs, when not overridden by higher-priority hosting configuration. |
| `ASPNETCORE_HTTP_PORTS` | `8080` in containers | ASP.NET Core HTTP port list. |
| `OPENWAVE_DISCOVERY_TRUSTED_PROXIES` | Unset | Optional trusted proxy IPs/CIDRs for secure client IP forwarding and accurate per-client registration and query rate limiting. Supports comma-separated or semicolon-separated values. Untrusted peers retain their socket IP to prevent IP spoofing. |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | Unset | ASP.NET Core switch where `true` accepts forwarded client IP/protocol headers from any peer, eliminating the need to configure trusted proxy IPs/CIDRs. Useful in dynamic Kubernetes environments but less secure without strict backend isolation, preferably enforced through Kubernetes `NetworkPolicy`. Do not combine with `OPENWAVE_DISCOVERY_TRUSTED_PROXIES` because Discovery rejects both together at startup. |
| `OPENWAVE_DISCOVERY_CLIENT_PER_MINUTE` | `120` | Maximum registration API requests per effective client IP per minute. |
| `OPENWAVE_DISCOVERY_PUBLISHER_PER_MINUTE` | `120` | Maximum authenticated registration mutations per publisher per minute. |
| `OPENWAVE_DISCOVERY_GLOBAL_PER_MINUTE` | `12000` | Global registration API request limit per minute. |
| `OPENWAVE_DISCOVERY_MAX_CLIENTS` | `20000` | Maximum tracked client IP rate-limit buckets. |
| `OPENWAVE_DISCOVERY_MAX_PUBLISHERS` | `20000` | Maximum tracked publisher rate-limit buckets. |
| `OPENWAVE_DISCOVERY_MAX_ENTRIES` | `10000` | Maximum active directory registrations. |
| `OPENWAVE_DISCOVERY_MAX_CHALLENGES` | `20000` | Maximum outstanding registration challenges. |
| `OPENWAVE_DISCOVERY_MAX_ENTRIES_PER_PUBLISHER` | `64` | Maximum active registrations per publisher. |
| `OPENWAVE_DISCOVERY_QUERY_CLIENT_PER_MINUTE` | `120` | Maximum directory queries per client IP per minute. |
| `OPENWAVE_DISCOVERY_QUERY_GLOBAL_PER_MINUTE` | `12000` | Maximum directory queries globally per minute. |
| `OPENWAVE_DISCOVERY_MAX_QUERY_CLIENTS` | `20000` | Maximum tracked directory query clients. |

Registration and query rate limits are independent. Shared NAT addresses share the effective client IP allowance. All numeric admission limits accept integers from 1 to 1,000,000. See [Network Limits](NETWORK-LIMITS.md) for fixed bounds and [Logging](LOGGING.md) for category filtering.

## Public hosting and trusted proxies

Terminate HTTPS at a controlled reverse proxy or ingress. Restrict access to the private HTTP backend, sanitize client-supplied forwarding headers, and enforce ingress rate limits, body-size limits, and DDoS controls. Without forwarding configuration, Discovery uses the socket peer IP for rate limits, which can group unrelated public clients behind the proxy.

Prefer `OPENWAVE_DISCOVERY_TRUSTED_PROXIES` for secure client IP forwarding, and set it to the actual immediate socket peers that may supply `X-Forwarded-For` and `X-Forwarded-Proto`. Prefer exact IPs and use narrow CIDRs only for trusted networks. IPv4 and IPv6 are supported, including IPv4-mapped peers. Separate 1–64 nonempty entries with commas or semicolons. Empty entries, malformed IPs/CIDRs, unspecified addresses, and catch-all ranges cause startup failure.

```bash
export OPENWAVE_DISCOVERY_TRUSTED_PROXIES='172.17.0.1,10.244.1.0/24'
```

Only the nearest forwarded hop is processed, and forwarded hosts are ignored. In a multi-proxy chain, the effective address may be another proxy, not the original client. The proxy must rebuild or sanitize forwarding headers. Protocol forwarding alone does not establish TLS security.

Docker can present the host bridge gateway as the socket peer. The public Terraform deployment detects that gateway and supplies the trusted address in `/etc/openwave/discovery-proxy.env`. Local callers or SSH tunnels sharing the gateway may also be able to forge headers, so restrict those paths. Kubernetes deployments must identify the actual ingress peer and enforce effective NetworkPolicy isolation. Avoid broad pod CIDRs that include unrelated workloads.

The alternative `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` trusts forwarded headers from any peer and requires independently enforced backend isolation. It must not be combined with the restricted list. Discovery also recognizes `DOTNET_FORWARDEDHEADERS_ENABLED` and `ForwardedHeaders_Enabled` when rejecting conflicting settings.

## Troubleshooting

| Symptom | Check |
|---|---|
| HTTP 429 for unrelated clients | Confirm the trusted socket peer and nearest forwarded IP. Check shared NAT and independent publisher/global quotas. |
| Startup failure | Check malformed limits, empty proxy entries, catch-all CIDRs, or conflicting forwarding modes. |
| Registration succeeds but tuning fails | Check the advertised UDP endpoint, firewall, and NAT. HTTP forwarding does not provide radio reachability. |
| Directory unavailable | Check HTTPS, service binding, and the registration URL. Existing radio connections do not require the service. |

Avoid persistent client IP logging unless required by an explicit operational policy.
