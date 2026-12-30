<p align="center"><a href="docs/preview/brochure-ru/01-Cover.png"><img src="docs/preview/thumbs/brochure-ru/01-Cover.webp" alt="DAIR Pro glass cover" width="100%"></a></p>
<h1 align="center">D’AIR Pro</h1>
<p align="center">Your music. Your space. Your sound.</p>
<p align="center"><strong>Windows x64</strong> · <strong>Local Hi-Fi playback</strong> · <a href="LICENSE">MIT License</a></p>

A local desktop music player for Windows, built for personal music libraries and high-quality playback.

<p align="center"><a href="docs/preview/DAIR-Pro-Library.png"><img src="docs/preview/DAIR-Pro-Library.png" alt="DAIR Pro music library with album artwork and playback controls" width="100%"></a></p>

## Trailer

https://github.com/user-attachments/assets/de9e14b0-921c-4dc1-bd72-fdee9d3b70d0

[Download the full 4K / 120 FPS trailer](https://github.com/ArchangelD/DAIR-Pro/raw/refs/heads/main/docs/preview/DAIR-Pro-Trailer-4K120-Preview.mp4).

Music: **Dominant** by **Punch Deck** ([original track](https://punchdeck.bandcamp.com/track/dominant), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)). Edited to a 60-second excerpt, with level adjustment and fades, synchronized to the trailer. No endorsement implied.

## Presentation

Click any preview to open the full-resolution image.

[Open the full gallery: 12 interface slides + 13 brochure pages](docs/preview/README.md)

### Interface gallery (English)

| | |
|:---:|:---:|
| [![Albums](docs/preview/thumbs/interface/01-Albums.webp)](docs/preview/interface/01-Albums.png) | [![Track list](docs/preview/thumbs/interface/02-Track-list.webp)](docs/preview/interface/02-Track-list.png) |
| [![Equalizer](docs/preview/thumbs/interface/03-Equalizer.webp)](docs/preview/interface/03-Equalizer.png) | [![Audio output](docs/preview/thumbs/interface/04-Audio-output.webp)](docs/preview/interface/04-Audio-output.png) |
| [![ReplayGain](docs/preview/thumbs/interface/05-ReplayGain.webp)](docs/preview/interface/05-ReplayGain.png) | [![Transitions](docs/preview/thumbs/interface/06-Transitions.webp)](docs/preview/interface/06-Transitions.png) |
| [![Lyrics](docs/preview/thumbs/interface/07-Lyrics.webp)](docs/preview/interface/07-Lyrics.png) | [![Sleep timer](docs/preview/thumbs/interface/08-Sleep-timer.webp)](docs/preview/interface/08-Sleep-timer.png) |
| [![Appearance](docs/preview/thumbs/interface/09-Appearance.webp)](docs/preview/interface/09-Appearance.png) | [![Artwork](docs/preview/thumbs/interface/10-Artwork.webp)](docs/preview/interface/10-Artwork.png) |
| [![Library layout](docs/preview/thumbs/interface/11-Library-layout.webp)](docs/preview/interface/11-Library-layout.png) | [![Animations](docs/preview/thumbs/interface/12-Animations.webp)](docs/preview/interface/12-Animations.png) |


### Product brochure (English) — 13 pages, including the cover

| | |
|:---:|:---:|
| [![HiFi Playback](docs/preview/thumbs/brochure-en/02-HiFi-Playback.webp)](docs/preview/brochure-en/02-HiFi-Playback.png) | [![Equalizer](docs/preview/thumbs/brochure-en/03-Equalizer.webp)](docs/preview/brochure-en/03-Equalizer.png) |
| [![TinyASR Voice Control](docs/preview/thumbs/brochure-en/04-TinyASR-Voice-Control.webp)](docs/preview/brochure-en/04-TinyASR-Voice-Control.png) | [![Music Library](docs/preview/thumbs/brochure-en/05-Music-Library.webp)](docs/preview/brochure-en/05-Music-Library.png) |
| [![Queue Playlists](docs/preview/thumbs/brochure-en/06-Queue-Playlists.webp)](docs/preview/brochure-en/06-Queue-Playlists.png) | [![Intelligent Discovery](docs/preview/thumbs/brochure-en/07-Intelligent-Discovery.webp)](docs/preview/brochure-en/07-Intelligent-Discovery.png) |
| [![Artwork Metadata](docs/preview/thumbs/brochure-en/08-Artwork-Metadata.webp)](docs/preview/brochure-en/08-Artwork-Metadata.png) | [![Synchronized Lyrics](docs/preview/thumbs/brochure-en/09-Synchronized-Lyrics.webp)](docs/preview/brochure-en/09-Synchronized-Lyrics.png) |
| [![Appearance Themes](docs/preview/thumbs/brochure-en/10-Appearance-Themes.webp)](docs/preview/brochure-en/10-Appearance-Themes.png) | [![Library Maintenance](docs/preview/thumbs/brochure-en/11-Library-Maintenance.webp)](docs/preview/brochure-en/11-Library-Maintenance.png) |
| [![Windows Android Connectivity](docs/preview/thumbs/brochure-en/12-Windows-Android-Connectivity.webp)](docs/preview/brochure-en/12-Windows-Android-Connectivity.png) | [![System Integration](docs/preview/thumbs/brochure-en/13-System-Integration.webp)](docs/preview/brochure-en/13-System-Integration.png) |

[Russian edition (13 pages)](docs/preview/README.md#product-brochure-russian)

> Album artwork and other third-party visual materials shown in screenshots belong to their respective rights holders and are not covered by the MIT code license. Acoustic fingerprinting requires separately installed Chromaprint/fpcalc.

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