# Mobile Application Design

Android and iOS are future targets. Retain the single application with Caster and Tuner modes, and reuse the protocol, network, persistence, media, and recording abstractions without adding platform-specific reverse dependencies.

| Area | Work required |
|---|---|
| Application hosts | Avalonia Android/iOS TFMs, responsive navigation, safe areas, input, and accessibility |
| Audio | OwnAudioSharp.Mobile behind an audio-device interface, route changes, Bluetooth, audio focus, permissions, and interruptions |
| Android background operation | Foreground audio service, notification, doze, roaming, and policy compliance |
| iOS background operation | AVAudioSession, permitted background audio mode, and suspension handling |
| Tuner Relay policy | Default to leaf listening, with optional foreground relaying only under suitable network, battery, and consent conditions |
| Network | IPv6, NAT traversal, network transitions, bandwidth limits, and data-use disclosure |
| Recording | Mobile storage APIs, supported codec/encoder abstractions, and permissions instead of assuming a desktop FFmpeg subprocess |
| Distribution | Mobile AOT, ABI builds, Apple/Google signing, store policy, and licensing |

Implement a leaf-only Android Tuner first, followed by an iOS Tuner and testing of device behavior and background operation. Add recording and recast through platform-appropriate abstractions before considering mobile broadcasting or relaying. Always-on relay operation is not promised on mobile. Keep desktop and headless workflows separate from mobile packaging.
