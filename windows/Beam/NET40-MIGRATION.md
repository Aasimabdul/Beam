# .NET Framework 4.0 compatibility port

## Status

This branch is a migration work area. It is **not a release-ready .NET 4.0 build** yet.

The current Windows player targets .NET Framework 4.8 and uses LibVLCSharp.WPF 3.9.3 plus VideoLAN.LibVLC.Windows 3.0.21. Changing only `TargetFramework` to `net40` is not a valid port: the playback layer and potentially its dependencies must be replaced or proven compatible.

## Migration requirements

- [ ] Select a playback backend that supports .NET Framework 4.0 and the intended Windows versions.
- [ ] Replace the LibVLC-specific view/player API without regressing HTTP/DLNA remote playback.
- [ ] Preserve play/pause, stop, seek, volume/mute, fullscreen, aspect modes, image display, and power-state handling.
- [ ] Reassess audio-track and subtitle selection. WPF `MediaElement` does not offer feature parity with VLC and codec support depends on installed Windows components.
- [ ] Audit linked `core/*.cs` files for APIs unavailable in .NET 4.0.
- [ ] Build using the .NET Framework 4.0 targeting pack on a Windows runner.
- [ ] Run the core tests and manual playback/receiver checks on a clean legacy Windows installation.
- [ ] Publish a new tag only after CI passes and the compatibility limits are documented.

## Release rule

Do not advertise Beam as .NET Framework 4.0-compatible until the Windows build and the legacy-OS smoke tests pass. Keep the existing .NET 4.8 release unchanged while this port is developed.
