# Beam

A free, local **DLNA cast receiver** for Android (phones, tablets, TV), Windows and Linux.
Cast video, music or photos from a device on the same Wi-Fi. No cloud, no account, no ads.

## Features

- Works with DLNA senders such as BubbleUPnP, VLC, Kodi and Windows "Cast to device".
- VLC playback on Android and Windows, mpv on Linux. Support depends on the stream and the device's decoders.
- Play, pause, seek, volume and mute, with audio and subtitle track selection on Android and Windows.
- Picture modes: Fit, Fill, 16:9, Crop.
- Starts by itself: on boot on Android, at sign-in on Windows (both can be turned off).

**Not supported:** Google Cast (YouTube and Chrome's Cast button).

## Use

**Android (10 or newer)**

1. Install the APK for your CPU (usually `arm64-v8a`) and open Beam once.
2. In Settings, tap **Allow auto-open** so the player opens when a cast starts.
3. Set Beam's battery use to **Unrestricted** if your phone stops it in the background.

**Windows (.NET Framework 4.6.1 or newer)**

1. Run `Beam-Setup.exe`, open Beam and allow **Private networks** in the firewall prompt.
2. Closing the window keeps Beam in the tray.
3. Keys: Space pause, arrows seek and volume, F full screen, M mute, V picture mode, Esc leave full screen or stop.

Beam is not code-signed, so SmartScreen may warn once: *More info, Run anyway*.

Downloads are on the [releases page](https://github.com/Aasimabdul/Beam/releases).

## Build

- Android: `./gradlew :app:assembleDebug`
- Windows: `dotnet build windows/Beam/Beam.csproj -c Release`
- Tests: `dotnet run --project tests -c Release`

## Releasing

Run `./scripts/setup-release.sh v0.3.0` from a trusted clone after `gh auth login`. It stores the Android signing key as GitHub Actions secrets. Back up `beam-release.jks` and its password: losing the key prevents APK updates.

## Beam for Linux (initial port)

The Linux desktop implementation is in `linux/`. It reuses the DLNA/UPnP core, uses an Avalonia desktop UI, and hands media playback to mpv/FFmpeg. The receiver no longer shows an idle mpv window over the Beam home screen; mpv opens its playback window only after a cast starts.

- Requires a Linux x86_64 desktop and `mpv` installed on the system.
- Build locally with `dotnet restore linux/Beam.Linux.csproj` then `dotnet run --project linux/Beam.Linux.csproj`.
- GitHub Actions builds a portable archive plus Debian and RPM packages.
- This is an initial port: seek position/duration reporting and desktop integration are still incomplete. Check the Linux workflow result before using its packages.


### Linux UI update

The refreshed Linux home screen starts the receiver automatically when Beam opens. Use **Rename** in the top bar to change the advertised device name without stopping the receiver. Playback controls include aspect ratio (Auto, 4:3, 16:9, 21:9), volume/mute, and brightness.

**Protocol note:** Beam advertises a DLNA/UPnP receiver. Windows' “Cast to device” works only where the sender chooses DLNA; Google Chromecast / Chrome's Cast protocol is different and is not supported by this build. Video opens in mpv, while playback adjustments remain available in Beam's window.

## Changelog

## Beam v0.3.0

- Windows: video plays inside the Beam window, with the controls docked below it.
- Android: playback waits for the screen to be ready and retries in software decoding if the hardware decoder fails.
- Beam starts automatically on Android boot and Windows sign-in.
- Hardware decoding for 4K HEVC: forced on Android, enabled on Windows.

## Beam v0.2.9

- Android release APKs are split by CPU architecture, avoiding the large universal APK that bundled every VLC native library. Install the APK matching your device ABI (usually `arm64-v8a` on modern phones).
- Reduced VLC network caching from 1000 ms to 500 ms to lower buffering memory use; streams on slow networks may need more buffering.

## Beam v0.2.8

- Prevent the player screen from closing during transient DLNA transport-state changes while a video is opening.

## Beam v0.2.7

- Fixed the picture modes (Fit, Fill, 16:9, Crop) showing a black screen, and the player controls in full screen.
- Android and Windows use the VLC playback engine for broad MKV/video-container and audio-codec support.
- Windows includes embedded audio/subtitle track selection and loading external subtitle files.
- Android player controls reflow on small screens; external subtitle loading uses the LibVLC subtitle API. Windows controls wrap to avoid clipping, with improved network-stream caching and reconnect handling.
- Linux keeps the Beam receiver window visible while waiting for a cast and uses mpv/FFmpeg for playback.
- Network changes trigger SSDP rediscovery with bounded retries; IPv4 discovery includes Wi-Fi hotspot interfaces where available. Release pipeline verifies the Android APK signature and publishes SHA-256 checksums for all release assets.
- Release assets include Android APK, Windows installer and complete portable bundle, plus Linux AppImage, Debian/RPM packages, and portable archive. Download the installer/portable ZIP rather than the standalone Windows EXE if you need all VLC runtime files.
