# Headless Application Logging

Discovery, Caster, and Relay use a shared console format with UTC timestamps, severity, category, and indented continuation lines. Recognized event headings are highlighted on supported terminals. Redirected output, `NO_COLOR`, and `TERM=dumb` use plain text. Logs display public station identities, endpoints, and operational events, not private keys or challenge secrets. Protect logs and define retention appropriate to the deployment.

## Discovery

Startup reports HTTP bindings, admission limits, and forwarding policy. Registration creation, changed refreshes, withdrawals, and expirations identify the affected station and publisher. Unchanged refreshes use a shorter format. Fingerprints and lease IDs may be shortened for display, while Debug includes complete public identifiers. Unauthenticated requests are labeled as claimed identities. Queries report scope, counts, and pagination without raw search text or fingerprint lists. Rejected requests are throttled by status and reason.

Category names have the prefix `OpenWave.Discovery.`:

| Category suffix | Event level | Purpose |
|---|---|---|
| `Server`, `Limits` | Information | Startup and shutdown, configured limits |
| `Security` | Information / Warning | Proxy policy, 409 conflicts, 400/401/429 rejections |
| `Registration` | Information | Creation, changed refresh, withdrawal |
| `Refresh` | Information | Unchanged refresh, short format |
| `Expiration` | Information | Expired lease removal |
| `Query` | Information | Directory scope or grouped route, result count, and pagination |
| `Challenge` | Debug | Challenge issuance, claimed identity |
| `Health`, `Request` | Debug | Health, favicon, and other requests |
| `Request` | Error | Unexpected request failure, with diagnostics retained by the framework |

HTTP 201 denotes a created lease, HTTP 200 a refresh, and HTTP 204 a successful withdrawal, including an already absent lease. A restart can turn a subsequent refresh into a new creation. A response failure does not prove that the mutation failed to commit. The health endpoint and favicon are excluded from directory admission quotas.

## Caster and Relay

Caster logs the station invitation, source, advertised endpoint, playback, and the status of optional STUN, reverse uplink, and directory registration. Relay logs its upstream mode, station, endpoint, limits, verified audio, and the station invitation for downstream peers. Periodic status lines report parent, children, verified frames, rejected frames, failovers, outbound drops, and send errors. Relay's fallback name is unverified until signed origin metadata arrives. A configured directory URL is displayed without credentials, path, query, or fragment.

| Category suffix | Purpose |
|---|---|
| `Server`, `Station`, `Network` | Startup, station identity, endpoint, and network information |
| `Directory` | Registration and renewal |
| `Audio`, `Status` | Audio and periodic status |
| Relay `Limits`, `Refresh`, `Upstream`, `Candidates` | Relay limits, renewal, connection recovery, and directory candidate lookup |

Application-specific category prefixes are `OpenWave.Caster.` and `OpenWave.Relay.`. Raw network details and successful candidate lookups are Debug diagnostics. Candidate failures and unacknowledged withdrawals are warnings rather than success messages.

## Filtering and terminal settings

| Environment variable | Purpose |
|---|---|
| `Logging__LogLevel__Default` | Set the default .NET logging level. |
| `Logging__LogLevel__<category>` | Set the level of a particular category, using its full name. |
| `NO_COLOR` | Disable colored output when set to a nonempty value. |
| `TERM` | `dumb` disables color. Other terminal capability hints may affect color rendering. |
| `COLORTERM`, `WT_SESSION` | Terminal capability hints for true color. |

Application categories default to Information, with Microsoft and System diagnostics normally limited to Warning. Available levels include Debug, Information, Warning, Error, and None. Set variables before launching the headless process or container.

Example for PowerShell:

```powershell
Set-Item 'Env:Logging__LogLevel__OpenWave.Discovery.Refresh' 'Warning'
Set-Item 'Env:Logging__LogLevel__OpenWave.Discovery.Query' 'Warning'
Set-Item 'Env:Logging__LogLevel__OpenWave.Discovery.Challenge' 'Debug'
```

Example for Windows Command Prompt:

```cmd
set Logging__LogLevel__OpenWave.Relay.Candidates=Debug
set Logging__LogLevel__OpenWave.Relay.Refresh=Warning
```

For Bash, use `env 'Logging__LogLevel__OpenWave.Relay.Candidates=Debug' ./openwave-relay ...`. Docker environment entries can use the same names. Diagnostic verbosity can expose public endpoints and local paths, so avoid unnecessary Debug logging in public deployments.
