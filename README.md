# Beam Cast

> The repository and package ids keep the original name "Beam" (`com.beam.app`, `Beam.exe`, `beam` on Linux); the app is called **Beam Cast**.

A tiny, free, fully local **cast receiver** for Android phones, tablets and Android TV.
Cast video, music or photos to it from another device on the same Wi-Fi and it plays them full-screen.
No cloud, no account, no ads. Framework APIs only (no dependencies), so the APK stays small and RAM use stays low.

## What works

**DLNA / UPnP MediaRenderer** (discovery via SSDP, control via SOAP, state via events):

- Works with BubbleUPnP, VLC, Kodi, Windows "Cast to device" and phone gallery/music apps that have a DLNA cast button.
- Plays what Android's own player can: MP4, MKV, WebM, 3GP, HLS, MP3, AAC, FLAC, OGG, WAV, and shows JPEG/PNG/WebP/GIF pictures.
- Play, pause, stop, seek, volume, mute; the sender sees the real state.
- Remote / D-pad: OK = play/pause, left/right = seek 10 s, Back = stop.

**Not supported:** Google Cast (Chrome tab/screen casting, YouTube's cast button). It is a different, Google-licensed protocol; Beam Cast
only implements DLNA/UPnP and never claims otherwise. Beam Cast is a *receiver*: it does not send media to other devices. DASH streams are not supported either (Android's MediaPlayer can't play them).

## Use

1. Open Beam Cast, tap **Turn on**. A small notification keeps the receiver alive (with a **Stop** button).
2. Optional: tap **Allow auto-open** so the player opens by itself when a cast starts (otherwise tap the notification).
3. In the sender app, pick the device named in Beam Cast.

The receiver only listens on your local network while it is on. Nothing is sent to the internet.

## Low RAM and storage

- No libraries. One foreground service, a few small threads, one MediaPlayer at a time, pictures capped at 2400 px.
- The protocol engine (`Upnp`, `UpnpDevice`, `MiniHttp`, `SsdpMsg`, `SsdpServer`) is plain Java with no Android classes and is
  tested on a normal JVM.

## Build

GitHub Actions builds an APK on every push to main and every pull request (artifact `Beam-debug-apk`). Locally: `./gradlew :app:assembleDebug`.
Min Android 10 (API 29).

## Releasing

Same as Fliq: create a keystore, add the secrets `KEYSTORE_B64`, `KEYSTORE_PASSWORD`, `KEY_ALIAS`, `KEY_PASSWORD`, then push a tag
such as `v0.1.0`.

## Beam Cast for Windows

Same idea on a PC: a single `windows/` project, built to one **Beam.exe** (about 120 KB). It targets .NET Framework 4.8, which is already part of Windows 10/11, so there is nothing to install.

- Download the latest build from the **latest-windows** pre-release, run `Beam.exe`.
- The Home screen shows live state and the steps. It says **Ready to cast** only while the receiver is really listening and a network is present; otherwise it says *Starting…*, *No network* or *Can't start* with the reason. It also shows how many sender searches were answered and whether a sender is connected or playing (measured, not assumed). **Settings** has the receiver name, picture mode, full-screen and start-with-Windows. Closing the window keeps Beam Cast in the tray.
- Picture modes while playing (press **V**, or **1 to 5**): **Fit**, **Fill** (zoom, trims edges), **Original** (native size), **Stretch** (fills the window, can distort), **16:9**. Older saved settings keep working.
- The player has a seek bar with elapsed time and duration, play/pause, volume and mute, full screen, and a **video brightness filter** (`[` / `]`). That filter only darkens/lightens the picture drawn by Beam Cast; it does not change your monitor's brightness.
- Keys: Space pause, ← → jump 10 s, ↑ ↓ volume, M mute, F full screen, Esc stop.
- Playback uses Windows' built-in media stack, so H.264 MP4 is the safe format. MKV/HEVC/etc. depend on codecs installed on the PC.
- The first run asks Windows Firewall for permission: allow **Private networks**.
- Not code-signed, so SmartScreen may warn once: *More info → Run anyway*.
- Phones need a DLNA sender app (VLC, BubbleUPnP, LocalCast, Web Video Caster…). YouTube/Chrome use Google Cast, which Beam Cast does not speak.

## Beam Cast for Linux

The Linux desktop app is in `linux/` (Avalonia UI). It reuses the DLNA/UPnP core and hands playback to **mpv**.

- Requires a Linux x86_64 desktop and `mpv` on the PATH. If mpv is missing, the Home screen says *Can't start* and shows the install hint; it never shows Ready.
- The Home screen starts the receiver automatically and shows the same measured state as Windows (network, discovery searches answered, sender connected/playing).
- Settings: rename the device (applied live), and **Player controls**: play/pause, seek bar with elapsed/duration, picture mode (**Fit / Fill / Original / Stretch**), forced ratio (4:3, 16:9, 21:9), volume/mute, full screen, and a **video filter** brightness slider (changes only the picture mpv draws, not the screen backlight).
- These controls live in the Beam Cast window and drive mpv. Video is shown in mpv's own window, which has its own on-screen controls; controls cannot be embedded in that window.
- Build locally: `dotnet restore linux/Beam.Linux.csproj` then `dotnet run --project linux/Beam.Linux.csproj`.
- GitHub Actions builds a portable archive, AppImage, `.deb` and `.rpm` (desktop entry **Beam Cast** with icon). Package ids stay `beam`.

## Status of verification

Compilation and the protocol/Ready-state unit tests run in GitHub Actions only. Real-device casting, Windows Firewall behaviour, multicast on your network and mpv playback have **not been tested by the author's tooling**: please test with a real sender and report back.

## Protocol note

Beam Cast advertises a DLNA/UPnP MediaRenderer. Windows' "Cast to device" works where the sender chooses DLNA; Google Cast is a different protocol and is **not supported**.
