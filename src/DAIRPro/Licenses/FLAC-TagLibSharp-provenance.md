# Dependency provenance: D

## Xiph FLAC 1.5.0, Win64 rebuild

- Xiph's official unmodified full release sources: https://downloads.xiph.org/releases/flac/flac-1.5.0.tar.xz (SHA-256 F2C1C76592A82FFFF8413BA3C4A1299B6C7AB06C734DEE03FD88630485C2B920, independently matched Xiph downloads inventory at https://www.xiph.org/downloads/).
- This copy includes libFLAC and the flac CLI, all upstream CMake scripts, source notices and third-party code used by the upstream CLI. Build-FLAC-1.5.0-MSVC.ps1 applies the one small downstream modification at build time: it sets the Windows FLAC target's OUTPUT_NAME to libFLAC so that both flac.exe and DAIR Pro's existing dynamic loader use libFLAC.dll. The script has all configure/build flags and verifies the source digest. Toolchain used: upstream Kitware CMake 3.31.8, MSVC 19.44.35230 toolset 14.44.35207, Windows SDK 10.0.26100.0, Release x64. The equivalent rebuild need not have byte-identical PE timestamps/debug metadata.
- libFLAC DLL: Xiph BSD-style terms, reproduced in FLAC-COPYING.Xiph.txt. flac separate CLI: GPL; see FLAC-COPYING.GPL.txt. Upstream incorporated component notices, including LGPL code, are within the complete source tarball; FLAC-COPYING.LGPL.txt reproduces its license text. FLAC-AUTHORS.txt provides attribution.
- Distributed binaries: flac.exe SHA-256 2CD7DAC0009E4A3ABE4DB7E28CD1CE8BB2242491CDF6ADE1DF3759D828C66F72; libFLAC.dll SHA-256 2D05ED51F1CD937048BAB9B40CDBBC7B3FEDF2CF09EA0CED81D3F61DF2BF4016.
- Ogg and pthreads not compiled in. Windows 10+ Universal CRT plus Microsoft Visual C++ v14 Redistributable (x64) are prerequisites, not bundled with this native pair. https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist
- The pre-rebuild upstream Win ZIP matched the original DAIR Pro binaries, but those contain additional static build components. That ZIP is audit evidence only and must not be distributed in this candidate.

## Mono TagLibSharp 2.3.0

- Binary: official NuGet TagLibSharp 2.3.0, lib/netstandard2.0/TagLibSharp.dll. SHA-256 DAD93B152D55CF6A58B2037BCF9DD34B45D87761FE5ED61A232B3D4641D2A5D3; matched DAIR Pro's shipped DLL to the cached NuGet package.
- Official matching release: https://github.com/mono/taglib-sharp/releases/tag/TaglibSharp-2.3.0.0 ; source tag archive at https://codeload.github.com/mono/taglib-sharp/zip/refs/tags/TaglibSharp-2.3.0.0 identifies commit b5ae84f2e84087bf160bb0471420200dd2b5d809, SHA-256 D154D28547EEC98D52EF38838055E0DD716571AAF0E7C18E0DF08A99C6A3DF33.
- NuGet metadata states LGPL-2.1-only; exact upstream license and attribution files are TagLibSharp-COPYING.txt and TagLibSharp-AUTHORS.txt. This copy is unmodified. The separately shipped TagLibSharp.dll can be replaced with an interface-compatible modified build. No restriction on reverse engineering of DAIR Pro for debugging modifications of this library should be imposed.


Distribute the narrow corresponding source archive taglib-sharp-2.3.0.0-library-source.zip, SHA-256 2E0C484EDD7903EE5406EDB780DC13EF3FBF7EF0E0EC6DA787F706FEDB3282CB. It carries the complete library source and build files from the verified tag, but not downstream-unneeded upstream test raw photographs/audio, whose redistribution rights were not verified. The original full tag ZIP is retained locally only for audit.
