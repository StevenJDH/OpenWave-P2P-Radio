# Desktop Implementation

## MVVM boundaries

`MainWindow` owns presentation, platform lifecycle, dialogs, notifications, rendering, and view wiring. Seven retained workspace controls bind to `MainWindowViewModel` and their individual view models. `Models/` holds `DesktopPreferences` and `FavoriteStation`, while infrastructure covers assembly metadata, OS integration, and sharing helpers. Code-behind handles UI-specific events rather than session logic.

`DesktopSessionCoordinator` is composed once per window. Its partial files group responsibilities such as Caster, Tuner, registration, discovery, recording, preferences, and URL activation. Commands are assigned before XAML initialization. `IDesktopSessionHost` abstracts dispatcher work and presentation services, and `SessionTransitionGate` serializes start and stop transitions. Worker code uses snapshots instead of reading controls directly. UI updates are dispatched, and obsolete callbacks are ignored after cancellation.

`TunerRelayService` owns endpoint selection and LAN advertisement independently of Avalonia. `DesktopDirectoryRegistration` manages publication for either network role, while `RegistrationDirectorySettings` separates the active directory URL from an editable draft. See [Discovery API](DISCOVERY-API.md#desktop-registration-lifecycle) for generation ownership and cleanup. Session shutdown awaits node-dependent tasks before disposing the node, and finalizes local recording and audio resources separately from directory withdrawal.

## Browsing and favorites

Discover groups results by station ID and public verification key. Server browsing retains at most four batches of 50 station groups, cancels superseded searches, and debounces text changes. Local page navigation makes no HTTP requests. An explicit load-more request appends distinct groups, and a failed refresh retains previous results. Each server page is a live view rather than a snapshot.

Matching manual LAN or directory results can supply learned candidates to an active Tuner without forcing handover. An exact identity lookup can import routes outside the current browse page. Imports exclude self and downstream children, respect normal cache priorities, and expire with learned routes. Manual browsing does not reset HTTP backoff, start periodic queries, or change the directory already selected for the session. Favorites uses exact grouped lookups for saved identities and optional LAN scans, retaining saved alternatives independently of transient availability.

## Persistence

`DesktopPreferencesStore` and `FavoriteStationStore` use source-generated JSON contexts and `ApplicationPaths` for per-user locations. The preference model retains separate Caster and Tuner settings, including source indexes (0 file, 1 folder, 2 playlist), recording format indexes (0 MP3, 1 M4A, 2 WAV, 3 FLAC), per-format quality indexes, and automatic versus manual host overrides. Invalid values use defaults. Missing preferences load silently. Invalid JSON, including JSON null, is backed up as `settings.json.invalid-<timestamp>-<id>.bak` before replacement. Unreadable settings or failed backups prevent overwrite. Discovery leases are never persisted.

`AtomicFileStorage` writes uniquely named same-directory temporary files, flushes them with `FileStream.Flush(true)`, and replaces the target with `File.Move`. The helper covers settings, favorites, station and publisher identities, and recording metadata. Failed writes normally retain the committed destination. Cleanup removes matching temporary files older than five minutes without applying them or touching final files. Fixed `<filename>.tmp` and `station-<guid>.tmp` names are recognized. Audio partial files are handled separately and retained for recovery. Atomic replacement does not guarantee directory-entry durability after power loss, and concurrent processes do not merge changes.

## URL activation and sharing

`UrlActivationArguments` validates command-line invitations. `UrlActivationBroker` forwards Windows and Linux activation to the first instance through the per-user `openwave-p2p-radio-url-<user-hash>` named pipe unless a new instance is explicitly requested. Ordinary launches remain independent. macOS uses Avalonia's `IActivatableLifetime` OpenUri event, queued until the UI is ready. Dialogs protect active sessions when an invitation arrives.

`DesktopApplicationMetadata` centralizes the Windows registry identifiers, Linux managed entry marker, pipe prefix, and macOS bundle ID `io.github.stevenjdh.openwave-p2p-radio`, which must match the release workflow. The Linux desktop entry uses `%u` and `x-scheme-handler/openwave`. Previous handlers are stored in `url-handler-previous-linux.txt` or `url-handler-previous-mac.txt` when necessary. Linux removes managed associations on unregistration, and macOS restores the previous handler or uses `lsregister` to remove registration. Windows registration adds a candidate without overriding the selected default. Platform operations report failures.

The Link Gateway in `site/` is built with Jekyll and published by `.github/workflows/gh-pages.yml` on relevant main-branch changes or manual dispatch. Set GitHub Pages source to GitHub Actions. Pull requests build and run link-parser tests without deployment. The gateway validates invitation structure, reads the encoded fragment, attempts one external launch, and retains a manual launch button. It cannot reliably detect installation. Desktop sharing uses repository metadata and static SVG assets with native Avalonia `DrawingImage` previews. The SVG adapter supports the bundled subset of paths, shapes, clips, colors and transforms. The direct invitation remains authoritative for all formats.

## Windows scrolling compatibility

`WindowsScrollInputStabilizer` filters suspected brief reversed fractional wheel bursts in each protected ScrollViewer. It delays an ambiguous reverse event until continuation or timeout confirms intent, then releases it through Avalonia routed input rather than forcing offsets. The policy is heuristic, since Windows can report precision touchpads as mice. Normal wheel input, sustained reversals, touchscreen gestures, horizontal or modified wheel input, and scrollbar dragging remain outside the intended filter.

The workspace, status panel, About license viewer, share textboxes in Station, Favorites ListBox, and Discover TreeView use independent state where applicable. Owned internal viewers attach after template application, and forwarded scrollbar events are processed only once. Independent nested scroll ranges are excluded from parent filtering. The license and share textboxes disable scroll chaining across platforms. Navigation, pointer/key presses, deactivation, viewport changes, and external offset changes cancel pending events. No native registration or P/Invoke is needed. Retest the policy on affected hardware after Avalonia upgrades.

The [Validation Guide](VALIDATION.md#desktop-and-platform-integration) contains regression checks for these components.
