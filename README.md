<p align="center"><img src="src/DAIRPro/Assets/DAIRPro-Full-Logo.png" alt="D’AIR Pro" width="460"></p>
<h1 align="center">D’AIR Pro</h1>
<p align="center">Your music. Your space. Your sound.</p>
<p align="center"><strong>Windows x64</strong> · <strong>Local Hi-Fi playback</strong> · <a href="LICENSE">MIT License</a></p>

A local desktop music player for Windows, built for personal music libraries and high-quality playback.

## Highlights
- Local music collection: tracks, albums, Hi-Res, favorites, history, search and cover-art browsing.
- WASAPI shared/exclusive and ASIO audio output, gapless playback and configurable EQ.
- 18-band and parametric sound processing, an Author Presets collection (Lobachev Drive and POP), playback queue and listening history.
- Synchronized lyrics with timed-word highlighting, artwork and metadata tools.
- Audio-based discovery with the included Vibe-Embed model.
- Optional on-device TinyASR voice search and playback commands (English, Russian, Ukrainian).
- Optional authenticated home-network sharing with the D’AIR Android companion.
- Adaptive themes, frosted glass appearance and a compact player.

## Installation
Windows x64 (Windows 10 1809 or newer; Windows 11 recommended). The installer includes the required .NET/WPF runtime; no separate .NET installation is needed. Download the Windows installer from [Releases](../../releases), install, then add a music folder. English is the default interface language for a fresh installation; Russian is selectable in Settings. The microphone and home-network sharing are off until activated.

## Privacy and third-party components
Local library files and settings remain on the device. Features that explicitly use online artwork/lyrics providers require network access; local voice recognition does not. See the bundled Licenses and Sources folders, including licenses for Vibe-Embed, TinyASR, dependencies and replaceable native libraries.

## Release status
Version 1.0.0.

## Build from source

Windows x64 with the .NET 8 and .NET 10 SDKs and ASP.NET Core runtime; optional Inno Setup 6.

    powershell -ExecutionPolicy Bypass -File .\build.ps1

The self-contained result is in artifacts/publish. Pass -InnoSetup with the path to ISCC.exe to produce an installer.

## License

Original project code: [MIT](LICENSE). Third-party components and models retain their own licenses; see the [notices](THIRD_PARTY_NOTICES.md). Product logos and trademarks are not licensed under MIT.

Created by Daniil Lobachev.