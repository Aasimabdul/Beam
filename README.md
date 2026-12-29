# Beam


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

A tiny, free, fully local **cast receiver** for Android phones, tablets and Android TV.
Cast video, music or photos to it from another device on the same Wi-Fi and it plays them full-screen.
No cloud, no account, no ads. Framework APIs only (no dependencies), so the APK stays small and RAM use stays low.

## What works

**DLNA / UPnP MediaRenderer** (discovery via SSDP, control via SOAP, state via events):

- Works with BubbleUPnP, VLC, Kodi, Windows "Cast to device" and phone gallery/music apps that have a DLNA cast button.
- VLC-backed playback on Android and Windows supports HEVC/H.265 and common MKV, MP4, WebM, 3GP, HLS, MP3, AAC, FLAC, OGG and WAV streams; Linux uses mpv/FFmpeg. Exact support depends on the stream, codec profile, runtime and device decoder capabilities. Android tries hardware decoding when available and can use VLC software decoding when needed.
- Play, pause, stop, seek, volume, mute; the sender sees the real state.
- Remote / D-pad: OK = play/pause, left/right = seek 10 s, Back = stop.

**Not supported yet:** Chrome tab/screen casting. Chrome's Cast menu talks Google's own protocol and official receivers are
licensed by Google, so this needs separate research. DASH streams are not supported either (Android's MediaPlayer can't play them).

## Use

1. Open Beam, tap **Turn on**. A small notification keeps the receiver alive (with a **Stop** button).
2. Optional: tap **Allow auto-open** so the player opens by itself when a cast starts (otherwise tap the notification).
3. In the sender app, pick the device named in Beam.

The receiver only listens on your local network while it is on. Nothing is sent to the internet.

## Low RAM and storage

- No libraries. One foreground service, a few small threads, one MediaPlayer at a time, pictures capped at 2400 px.
- The protocol engine (`Upnp`, `UpnpDevice`, `MiniHttp`, `SsdpMsg`, `SsdpServer`) is plain Java with no Android classes and is
  tested on a normal JVM.

## Build

GitHub Actions builds an APK on every push (artifact `Beam-debug-apk`). Locally: `./gradlew :app:assembleDebug`.
Min Android 10 (API 29).

## Releasing

Create and keep a permanent Android signing key, then run `./scripts/setup-release.sh v0.2.9` from a trusted local clone after `gh auth login`. The script stores `KEYSTORE_B64`, `KEYSTORE_PASSWORD`, `KEY_ALIAS`, and `KEY_PASSWORD` as GitHub Actions secrets. Back up `beam-release.jks` and its password securely: losing the key prevents in-place APK updates. Release builds now require these secrets; they will not silently publish a one-off signing key. Release artifacts include `SHA256SUMS` for integrity checks.

## Beam for Windows

Same idea on a PC: a single `windows/` project, built to one **Beam.exe** (about 120 KB). It targets .NET Framework 4.6.1 (the minimum supported by the current LibVLCSharp.WPF dependency). A PC with only .NET Framework 4.6.0 must install .NET Framework 4.6.1 or later before Beam can run.

- Download **Beam-Setup.exe** from the [latest Windows release](https://github.com/Aasimabdul/Beam/releases/tag/latest-windows), double-click it, and follow the installer. It creates a Start Menu shortcut and can optionally create a desktop shortcut or launch Beam after installation. A portable `Beam-windows.exe` is also provided.
- Home screen says **Ready to cast** with the steps; **Settings** has the receiver name, picture mode, full-screen and start-with-Windows. Closing the window keeps Beam in the tray.
- Picture modes while playing (press **V**, or **1 2 3 4**): **Fit**, **Fill**, **16:9**, **Crop**.
- Keys: Space pause, ← → jump 10 s, ↑ ↓ volume, M mute, F full screen, Esc stop.
- Playback uses the bundled VLC engine for broad container/audio/video support, including MKV and common audio formats. The player has **Audio** and **Subtitles** menus: choose embedded tracks or load an external `.srt`, `.ass`, `.ssa`, `.vtt` or `.sub` file. Controls wrap/reflow on narrow windows and Android screens.
- The first run asks Windows Firewall for permission: allow **Private networks**. If a sender sets a media URI but omits the separate DLNA Play command, Beam now starts playback when the media opens; an explicit Pause command still pauses it.
- Not code-signed, so SmartScreen may warn once: *More info → Run anyway*.
- Phones need a DLNA sender app (VLC, BubbleUPnP, LocalCast, Web Video Caster…). YouTube/Chrome use Google Cast, which Beam does not speak.

## Beam for Linux (initial port)

The Linux desktop implementation is in `linux/`. It reuses the DLNA/UPnP core, uses an Avalonia desktop UI, and hands media playback to mpv/FFmpeg. The receiver no longer shows an idle mpv window over the Beam home screen; mpv opens its playback window only after a cast starts.

- Requires a Linux x86_64 desktop and `mpv` installed on the system.
- Build locally with `dotnet restore linux/Beam.Linux.csproj` then `dotnet run --project linux/Beam.Linux.csproj`.
- GitHub Actions builds a portable archive plus Debian and RPM packages.
- This is an initial port: seek position/duration reporting and desktop integration are still incomplete. Check the Linux workflow result before using its packages.


### Linux UI update

The refreshed Linux home screen starts the receiver automatically when Beam opens. Use **Rename** in the top bar to change the advertised device name without stopping the receiver. Playback controls include aspect ratio (Auto, 4:3, 16:9, 21:9), volume/mute, and brightness.

**Protocol note:** Beam advertises a DLNA/UPnP receiver. Windows' “Cast to device” works only where the sender chooses DLNA; Google Chromecast / Chrome's Cast protocol is different and is not supported by this build. Video opens in mpv, while playback adjustments remain available in Beam's window.
