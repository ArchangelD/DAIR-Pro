# Third-party components

Original D’AIR Pro source is MIT licensed. Separate dependencies and model data retain their individual terms.

- [Dependency licenses, notices and provenance](src/DAIRPro/Licenses)
- [Matching source archives and build recipes](src/DAIRPro/Sources)
- [SuperEQ source and distribution materials](src/DAIRPro/Native/SuperEQ-source)
- [TinyASR local recognition files](src/DAIRPro/Native/TinyASR) and [notices](src/DAIRPro/Licenses/TinyASR)
- [Vibe-Embed model license and attribution](models/VibeEmbed)
- [Roboto font license](src/DAIRPro/Assets/Lyrics/Roboto-LICENSE.txt)

Some native and managed libraries are separately distributed and replaceable. Stable pre-release storage and protocol identifiers are retained solely for compatible upgrades and companion clients.
## Distribution inventory (Windows 1.0.0)
| Component | License / redistribution terms |
|---|---|
| D’AIR Pro original code | MIT |
| NAudio 2.2.1, ONNX Runtime 1.25.1, YamlDotNet 18.1.1, .NET/WPF 8.0.33, .NET/ASP.NET Core 10 runtime, System.Numerics.Tensors 9.0.0 | MIT, with upstream third-party notices |
| SuperEQ (foobar2000 equalizer component 1.1) and TagLibSharp 2.3.0 | LGPL-2.1; separate replaceable DLLs and corresponding source included |
| libFLAC 1.5.0 / standalone flac.exe | Xiph BSD / GPL-2.0-or-later respectively; source and build recipe included |
| TinyASR engine and models | Apache-2.0, pinned engine c2e03f26442ab2e4b9e14c3919a85eede2f86d84 and model 0b8ad96c026b90e3d47e20fa2b3d7b0c87a68239; Silero VAD MIT |
| Vibe-Embed v1.2 audio model | Apache-2.0, revision 8732fc14f199cd3a55b373ea3891b98fc177522e; upstream credits retained |
| Roboto Bold | Apache-2.0 (bundled font license) |
| Windows SDK.NET.Ref 10.0.19041.57 | Microsoft SDK license; unmodified listed WinRT redistributables only |
| Inno Setup | Inno Setup license |

No foobar2000 player executable or proprietary SDK is distributed. Only the separately licensed SuperEQ implementation is incorporated. No third-party music, commercial album covers, lyrics, or promotional soundtrack is granted an MIT license. This license applies to the original project code, not trademarks or third-party media.

## LGPL / GPL
The corresponding library and CLI sources and build recipes accompany the binary distribution. The two LGPL libraries may be replaced with interface-compatible modified DLLs while the application is closed; users may modify the application and reverse engineer it to debug these library modifications. The standalone GPL FLAC command-line utility is separately invoked, not linked into our MIT application.

## Windows SDK
The separate installer agreement concerns only the unmodified Microsoft redistribution files. The official [SDK terms](https://learn.microsoft.com/en-us/legal/windows-sdk/license) and [redistributable list](https://learn.microsoft.com/en-us/legal/windows-sdk/redist) are included in Licenses. The MIT grant does not extend to those files.