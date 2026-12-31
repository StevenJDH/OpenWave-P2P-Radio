# Testing and Validation

This guide centralizes automated checks, manual regression scenarios, and release requirements. Procedures describe expected results rather than completed validation. Run network and fault-injection tests against isolated development systems. Use permitted audio fixtures and headphones for microphone tests.

## Build and automated tests

Install the .NET 10 SDK, platform audio/graphics prerequisites, and the native toolchains described in the [FFmpeg Build Guide](FFMPEG-BUILD.md) and [RNNoise Build Guide](RNNOISE-BUILD.md). From the repository root:

```bash
dotnet --info
dotnet restore OpenWave.P2P.Radio.slnx
dotnet build OpenWave.P2P.Radio.slnx -c Release -warnaserror
dotnet test --solution OpenWave.P2P.Radio.slnx -c Release
dotnet run --project src/OpenWave.Desktop -c Release
```

The repository uses Microsoft.Testing.Platform through `global.json`. Test files and namespaces are grouped by their primary project or subsystem under `src/OpenWave.Tests/`. Run the full suite before publishing. The following areas identify important regression coverage in `OpenWave.Tests` rather than prescribing separate duplicate runs:

| Area | Representative test classes |
|---|---|
| Wire format and control | `ProtocolTests`, `NonceHandshakeTests`, `ControlSessionTests`, `StableIdentityTests` |
| UDP recovery and congestion | `ConnectionRetryPolicyTests`, `VerificationBudgetTests`, `OutboundPeerQueueTests`, `PeerCapacityNetworkingTests` |
| NAT and reverse uplink | `StunWireTests`, `ReverseUplinkTests` |
| Directory ownership and admission | `DirectoryPublisherTests`, `DirectoryRegistrationSecurityTests`, `DirectoryRegistrationPolicyTests`, `DirectoryRegistrationRateLimiterTests`, `DirectoryQueryAdmissionTests`, `TrustedDiscoveryProxiesTests` |
| Grouped browsing and recovery | `DirectoryGroupedBrowseTests`, `DirectoryQueryTests`, `DirectoryCandidateRefreshServiceTests`, `FavoriteDirectoryRefreshTests` |
| Desktop state and relaying | `DesktopViewModelTests`, `DesktopDirectoryRegistrationTests`, `SessionTransitionGateTests`, `TunerRelayTests`, `DesktopPersistenceTests`, `PeerCapacityEstimatorTests` |
| Files and playback | `AtomicFileStorageTests`, `StationIdentityPersistenceTests`, `FfmpegRuntimeTests`, `PlayoutCountersTests` |
| Logging | `DiscoveryLoggingTests`, `RelayLoggingTests` |

Tests exercise policy and loopback behavior but do not replace hardware, public NAT, actual deployment, or Native AOT execution.

### Code coverage

In Visual Studio, select `src/OpenWave.Tests/coverage.runsettings` under `Test` > `Configure Run Settings` > `Select Solution Wide runsettings File`, then select `Test` > `Analyze Code Coverage for All Tests`. The report groups coverage by project. The shared settings file excludes generated sources under `obj`, including COM interop and ASP.NET Core request delegates. Verify that Desktop (`openwave-p2p-radio.dll`) and Discovery (`openwave-discovery.dll`) appear in the results. The report should exclude `OpenWave.Tests.dll`.

When [FFmpeg](../AUDIO-FILE-FORMATS.md#ffmpeg-runtime) is unavailable, the test runner skips recording and playback integration tests that require it. This can lower the test coverage. The Ubuntu coverage job installs FFmpeg if needed and sets `OPENWAVE_TEST_REQUIRE_FFMPEG=1` so a missing executable fails the job. To generate a comparable Cobertura report locally, make sure FFmpeg is available and run the following command from the repository root.

```bash
dotnet tool install --global dotnet-coverage --version 18.12.0
dotnet-coverage collect "dotnet test" --settings src/OpenWave.Tests/coverage.runsettings -f cobertura -o coverage.cobertura.xml
```

Open `coverage.cobertura.xml` at the path shown in the test output. Multiply the `line-rate` value on the root `<coverage>` element by 100 to get the overall line coverage percentage.

## Desktop and platform integration

| Scenario | Expected result |
|---|---|
| LIVE and RECAST navigation | The Station workspace remains available for sharing and registration. The active role remains selected, and disabled navigation is visually distinct. Stop restores idle controls. |
| Microphone selection | Refresh and choose input while idle or recasting, then switch to LIVE. A pending refresh must not overwrite the selection after transition. LIVE locks input selection. |
| Window and preferences | Normal/maximized state, separate role preferences, recording quality, and visualization persist. Closing minimized retains the previous normal/maximized state. Invalid settings back up before replacement, while unreadable settings remain protected. |
| Identity persistence | Restart Desktop, Caster, and Relay. Keys persist independently. Regeneration changes only the selected station identity and invalidates earlier invitations. Simulate failed writes and stale temporary files without overwriting committed files. |
| Capacity and numeric controls | Test default/invalid/minimum/maximum values, zero recommendations, reverse-uplink reservation, and aggregate calculations against the [Capacity Examples](../CAPACITY-ESTIMATOR.md). Applying changes only the next session's peer limit. Numeric wheel input scrolls the page without changing values. |
| URL handler | Register, select default where required, open valid and malformed invitations from browser/OS with no instance, idle Tuner, active Tuner, and active Caster. Test Cancel, Current, and New, explicit new instance, and unregistration. Move the application, check that an outdated OpenWave registration offers `Update URL handler`, then open an invitation from the new location. Verify that a current registration, a different default application and unverified entries are preserved. Repeat on each OS using release packages. |
| Station sharing | Check all Markdown/HTML styles, previews, copy output, and the Link Gateway's decoded invitation. Change the advertised endpoint and confirm new snippets change without altering previously posted links. |
| Status panel and scrolling | At minimum and maximized sizes, check scrollable diagnostics, more-content indicator, and fixed Stop control. Test keyboard, ordinary wheel, touchpad reversals, boundary gestures, scrollbar track/drag, nested lists, license text, and share textboxes. Windows filters must not duplicate events, and Linux/macOS must retain native scrolling. |

Run the pure scrolling-policy tests under `src/OpenWave.Tests/Desktop/Workarounds` and repeat hardware checks outside the debugger after Avalonia upgrades. Verify the Link Gateway's parser and local hosting independently:

```bash
node --test site/_tests
cd site
bundle exec jekyll serve
```

For a Docker Compose preview with live reload, run `make start-site` from the repository root and open http://localhost:4000/. Use `make start-site clean=1` to rebuild without cached layers, `make logs-site` to follow Jekyll logs, and `make stop-site` to stop the preview. The service worker registration is disabled on `localhost`, `127.0.0.1`, and `[::1]`. Use http://openwave.localhost:4000/ to test the worker locally. Visit the local `/listen/#invite=...` route with a fully encoded valid invitation and a registered desktop application. Check the manual launch fallback and Pages deployment separately in supported browsers.

## Audio and recording

Use two desktop instances or computers, one Caster and one Tuner, with working capture and output devices. Confirm LIVE speech and signed RECAST audio, verified frames, increasing Played counts, and appropriate recording. Test Windows, Linux, and macOS with real devices and permissions.

| Scenario | Expected result |
|---|---|
| Microphone effects | Compare both effects off, RNNoise alone at 0/80/100%, gate alone, and both on. Verify speech, input meters, gate threshold drag, hold/release, and silence readings. Missing or incompatible RNNoise bypasses suppression. RECAST and playback are unaffected. |
| Output-device change | Disconnect and reconnect Windows output hardware during playout. Backend fallback and device-ID invalidation allow later sessions to enumerate the current devices. A default-setting change alone may not trigger a device transition. |
| Playout and PLC | Stable playback produces approximately 50 normal frames/s. Deliberately omit or reorder frames after buffering starts. Concealed counts increase at missing deadlines, not during startup buffering. |
| Visualization | Switch Spectrum, Neon waveform, Amber pulse, and Dancing sheep during LIVE, RECAST, and offline playback. Check fixed FFT regions, onset animation, reset on stop/stall, saved selection, and unchanged audio. |
| Local sources | Test MP3, AAC/ALAC M4A, WAV, and FLAC with spaces and non-ASCII paths, folders, and M3U/M3U8 labels. Verify title/artist/album fallback and remote signed metadata. |
| Playlist operation | Verify shuffle/repeat changes at track/pass boundaries, natural completion, local monitor toggling, and monitor failures. Add, replace, or delete files during playback and test empty-folder standby, polling fallback, and corrupt-file recovery. |
| Recording | Test every format/quality, start/stop midstream, repeated recording, format locking, metadata offsets, standby pause, and empty-recording removal. Caster does not record RECAST and Tuner does not record offline playback. |
| Encoder failures | Exercise missing FFmpeg, disk-full, malformed inputs, forced encoder termination, failed remux, and restart. Stream continues where appropriate and partial audio remains available for recovery. Verify final WAV/RF64 over 4 GiB and remuxed M4A on actual players. |

## Networking and resilience

For loopback, start two desktop application instances. Change only the invitation host to `127.0.0.1`, preserving station ID, public key, and port, and join in Tuner. Check the Caster child count and increasing verified/played frames. Repeat over a real LAN with UDP 43120 and multicast UDP 43121 allowed, including with internet disconnected. Then attach a Relay or a Tuner Relay as an intermediate hop. The downstream Tuner must retain the origin identity and connect through the intermediate endpoint. Stop the parent and verify known-route recovery without promising uninterrupted audio.

| Scenario | Expected result |
|---|---|
| Endpoint override | `radio.example.com:9000` advertises separate host/port while Caster binds 43120. LAN discovery uses the local port. Reject invalid ports, URL, and IPv6 input. Clearing the host restores automatic detection. |
| Caster port contention | With STUN advertisement, first instance reserves UDP 43120 at startup and second enters Tuner with Caster disabled. Port recovery preserves active navigation locks. Normal mode does not reserve or poll until a bind fails, and releases availability probes. |
| Tuner Relay port | Occupy UDP 43122 and confirm fallback to an available port without advertising an invalid manual forwarding endpoint. Automatic LAN advertisement requires recent verified audio and never runs during offline playback. |
| STUN | Test diagnostic-only, advertisement, mapped IP and port precedence, refresh, temporary mapping retention, and fallback. Probe the correct socket for each role. Confirm external reachability separately. |
| Recovery | Unreachable initial invite remains Connecting, while loss after a successful connection displays Reconnecting. Prolonged failures back off, recovery resets delays, and a new endpoint wakes retries without renewing old observations. Re-resolve DNS after an address change and retain cached IPs when lookup fails. |
| Reverse uplink | Use a pinned origin invitation and a reachable Relay with `--accept-uplink`. Test wrong origin proof, Relay restart, failed handshakes, keepalive expiry, Caster stop, and real outbound-only NAT connectivity. Confirm local direct listening can coexist. |
| Congestion | Block or slow one child's sends. Other peers continue, stale frames drop, local pressure reduces new admissions and clean samples restore slots without evicting existing children. Three consecutive send failures remove the affected child. |
| Wire validation | Reject unsupported discriminator, forged nonce responses, incorrect control-session nonces, modified signed flags, duplicates, and older signed epochs. A newer verified epoch resets replay state, while changing parent alone does not. |
| Verification limits | Inject malformed, duplicate, and forged traffic in isolation and exceed the bounded signature-verification budget. Check recovery and CPU use. Exercise STUN transaction, endpoint, attribute padding, and fingerprint validation. |

For fixed timing values, limits, and supported ranges, use [Network Limits](../NETWORK-LIMITS.md). Test real NAT/CGNAT separately from STUN observation. A directory or mapping success is not a connectivity test.

## Directory and HTTP contract

Start a disposable local Discovery instance. Validate the OpenAPI contract using the offline schema bundle:

```bash
dotnet run scripts/validate-openapi.cs
```

The [Validation Bundle](../../scripts/openapi-3.2-validation/README.md) documents schema provenance, positive/negative controls, and limitations. Schema validation does not exercise signatures, example instances, or HTTP endpoints. The following local requests require `curl` and `jq`:

```bash
dotnet run --project src/OpenWave.Discovery -- --urls http://127.0.0.1:5080
```

In another terminal, with `curl` and `jq` installed:

```bash
base=http://127.0.0.1:5080
curl -fsS "$base/health"
curl -sS -o /dev/null -w '%{http_code}\n' "$base/favicon.ico"

# Populate temporary, genuinely signed listings (no audio streams).
dotnet run scripts/test-register-dummy-stations.cs "$base"

# Bounded browse, including an empty filter.
curl -fsS --get "$base/stations/browse" \
  --data-urlencode 'search=jazz' --data-urlencode 'page=1' \
  --data-urlencode 'limit=10' | jq .

# Obtain an exact fingerprint from one station group.
result=$(curl -fsS --get "$base/stations/browse" --data-urlencode 'limit=1')
fingerprint=$(jq -er '.Stations[0].Fingerprint' <<< "$result")

# Exact lookup and station-specific candidate sampling.
curl -fsS --get "$base/stations/lookup" \
  --data-urlencode "stations=$fingerprint" | jq .
curl -fsS --get "$base/stations" \
  --data-urlencode "station=$fingerprint" --data-urlencode 'sample=true' \
  --data-urlencode 'limit=8' | jq .

# Raw cursor pagination: request at most one additional page explicitly.
page=$(curl -fsS --get "$base/stations" --data-urlencode 'limit=1')
jq . <<< "$page"
cursor=$(jq -r '.NextCursor // empty' <<< "$page")
if [[ -n "$cursor" ]]; then
  curl -fsS --get "$base/stations" --data-urlencode 'limit=1' \
    --data-urlencode "after=$cursor" | jq .
fi
```

The dummy station script creates 27 temporary signed Caster registrations, without broadcasting, refreshing, or withdrawing. Initial publication normally requires 54 POST requests. Listings expire after 42 seconds, so queries and pagination must run promptly. A Desktop page size of 25 shows two pages in an otherwise empty directory.

| Scenario | Expected result |
|---|---|
| Ownership and challenges | Multi-hop Caster, Tuner Relay, and Relay leases share the station identity but own distinct publisher/endpoint IDs. Reject mismatched keys, tampered signatures, cross-owner mutation, and replay. Verify challenge rotation, one fresh retry on conflict, refresh, and authenticated withdrawal. |
| Directory outage | Existing UDP audio continues. A challenge failure before submission needs no withdrawal. A lost submission response retains cleanup capability. Restart Discovery and confirm publishers recreate listings. Killed publishers expire by TTL. |
| Live registration | Toggle both independent role preferences while broadcasting/listening. Editing the URL must not send requests before Apply. Invalid drafts cannot apply. Apply or Enter commits a valid changed URL, while stop hides Apply and retains the draft for the next startup. |
| Withdrawal and retry UI | Unreachable Discovery must not delay Desktop shutdown. Rapid disable/re-enable, URL changes, and new sessions must not allow stale workers or late withdrawals to overwrite new status or delete a new lease. Check pending/error retries and stable green on successful refreshes. |
| Locality policy | Private endpoints may register with loopback/local directories, not public ones. Test local HTTPS DNS, mixed/public/unresolvable targets, and eligible public STUN mappings. Reverse Relay registers a public advertised endpoint through loopback Discovery independently of the Caster. |
| Grouped reads | Test search by name, ID, host, and host:port, exact identity lookups, cursor syntax, duplicate/invalid parameters, bounded results, and endpoint truncation. Load more and pagination must respect the Desktop cache and cancel superseded searches. |
| Favorites and active discovery | Test saved identity refresh, LAN option, unavailable stations, preferred endpoints, and manual imports into a listening session without forced handover or periodic worker changes. |
| Independent read admission | Set `OPENWAVE_DISCOVERY_QUERY_CLIENT_PER_MINUTE=2` on a disposable instance. Two listing requests, including malformed parameters, consume the window, and the third returns 429. Health and valid registration remain available. Repeat with a small global quota across distinct client IPs and verify reset. |
| Proxy trust | Test exact IP/CIDR, IPv4-mapped peers, malformed/catch-all rejection, and conflicting forwarding modes. Only the nearest trusted forwarded IP/protocol is used, and forwarded hosts remain ignored. Untrusted peers cannot choose a new bucket with forged headers. |
| Deployed ingress | Use valid signed registrations from two distinct effective public IPs, exhaust one allowance, and verify the other remains eligible subject to publisher/global limits. Check direct local access, header sanitization, and backend isolation after network changes. |
| Logs | Confirm acknowledged HTTP codes match creation/refresh/withdrawal, expiry, and rejection logging, category filtering, escaped control characters, plain redirected output, and no private keys, challenges, or raw query filters. Test interactive titles and terminal capability fallback on supported OSes. |

## Native runtimes and containers

Build and stage the appropriate RID using `make build-native`, then run `make test-native`. RNNoise uses the native project CTest suite for API and CPU dispatch. FFmpeg Build and Stage perform strict smoke checks covering PE/ELF/Mach-O architecture, system dependencies, LGPL profile, supported audio codecs and containers, metadata, resampling, quality settings, forced RF64, fragmented M4A remux, lossless round trips, path handling, and malformed-file rejection. For comparison with host FFmpeg, `test-ffmpeg.sh` supports `--functional-only`, which is not used for release validation.

The build workflow runs the [FFmpeg Runtime Verification](FFMPEG-BUILD.md#runtime-verification) regression tests on Windows, Linux, and macOS as its final step, after `End SonarCloud analysis` when enabled. From the repository root:

```powershell
pwsh -File .github/scripts/test-ffmpeg-runtime-verification.ps1
```

The tests require PowerShell 7, `readelf` on Linux, and `lipo` on macOS, but do not require a compiled FFmpeg runtime, source downloads, or native cache. They use the host PowerShell executable as a native binary fixture. Coverage includes valid runtimes, paths with spaces, missing or empty required files, invalid or duplicate build-record fields, executable tampering, invalid binary headers with matching digests, architecture mismatch, published-file mismatch against a reference, and Unix executable permission restoration. Linux additionally checks x64 and ARM64 header-only fixtures on the same host.

Verify the copied runtime appears in the application base directory, is executable on Unix, and reports the expected `-version`, decoders, encoders, demuxers, and muxers. Run the application from a different working directory. On Windows, inspect a running child process and compare the thin executable hash with `BUILD-CONFIG.txt`:

```powershell
Get-CimInstance Win32_Process -Filter "Name = 'openwave-ffmpeg.exe'" |
    Select-Object ProcessId, ParentProcessId, ExecutablePath, CommandLine |
    Format-List
Get-FileHash .\FFmpeg\openwave-ffmpeg.exe -Algorithm SHA512
```

The merged and signed macOS helper does not have the same digest as either thin build. Verify both slices, helper execution, and nested bundle signatures on macOS. Run the packaged desktop application and headless Caster without FFmpeg on `PATH`. Verify that unrecorded radio, the headless Relay, and Discovery work without any FFmpeg executable.

In a test copy, remove the bundled executable and put both `ffmpeg` and `openwave-ffmpeg` on `PATH`. Verify that OpenWave selects its own build even when standard FFmpeg appears first. Remove `openwave-ffmpeg` from `PATH` and restart. Check that the first local playback, RECAST, or recording shows one warning and subsequent uses do not repeat it. Verify that an invalid bundled executable still reports an error and that release verification rejects incomplete bundles.

For a local Linux AMD64 Caster container, build the matching native runtime and publish from the repository root:

```bash
make build-ffmpeg rid=linux-x64
dotnet publish src/OpenWave.Caster -c Release -r linux-x64 --self-contained true \
  -p:PublishAot=true -p:RequireBundledFfmpeg=true -o src/OpenWave.Caster/publish/amd64
docker buildx build --platform linux/amd64 --load -f src/OpenWave.Caster/Dockerfile \
  -t openwave-caster:local .
docker run --rm --entrypoint /app/FFmpeg/openwave-ffmpeg openwave-caster:local -version
docker run --rm openwave-caster:local --version
```

For ARM64, use `linux-arm64`, `publish/arm64`, and `linux/arm64`. Test actual non-root RECAST, read-only media, and writable identity mounts, direct/relay/reverse paths, SIGTERM, and preserved identity. Dockerfile checks validate decode and metadata in the final chiseled image. Repeat local Discovery and Relay operation using the [Container Guide](../CONTAINER-LOCAL-TESTING.md). Verify both platform manifests and architecture aliases from the registry using `docker buildx imagetools inspect`. Confirm the consolidated source archive reconstructs every RID and matches the distributed runtime records and notices.

## Release requirements

The release matrix covers Windows, Linux, and macOS x64/ARM64. Test native packages on each supported platform rather than relying solely on successful unit tests. Use the [Release Workflow](RELEASES.md) for packaging procedures.

- [ ] Restore and build with warnings as errors, pass all tests and the SonarCloud quality gate, and keep cognitive complexity below 15 per method.
- [ ] Native AOT and runtime smoke tests pass on all six RIDs, including macOS universal binaries, signatures, URL handling, and actual microphone permissions.
- [ ] The FFmpeg and RNNoise native tests pass, the required notices and matching source asset are available, and the non-root Caster containers run on both architectures.
- [ ] Exercise long-running audio, device removal, standby/resume, non-ASCII paths, high fan-out, reconnect storms, 0/1/5/10% loss, reordering, and 50–300 ms jitter. Measure CPU, RSS, latency, buffer depth, drops, and clock drift.
- [ ] Validate signed media, ownership, replay, failover, UDP admission, STUN, and reverse uplink on real networks. Evaluate denial of service, amplification, and malformed Opus/URI input independently.
- [ ] Review peer authentication, transport trust boundaries, and supported network connectivity. Establish user consent, privacy policy, and security reporting before public operation.
- [ ] Verify public HTTPS ingress, trusted proxies, quotas, monitoring, log retention, and key backups. Review dependency advisories, licenses, music rights, and release signing/notarization.
- [ ] Complete accessibility and cross-platform UI checks. Track unresolved requirements and avoid claiming production readiness solely from builds or source review.

Mobile platform validation is a separate future scope described in the [Mobile Application Design](MOBILE-DESIGN.md).
