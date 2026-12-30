param([Parameter(Mandatory=$true)][string]$CMake,[Parameter(Mandatory=$true)][string]$Work)
$ErrorActionPreference='Stop'
$hash='F2C1C76592A82FFFF8413BA3C4A1299B6C7AB06C734DEE03FD88630485C2B920'
$src=Join-Path $PSScriptRoot 'flac-1.5.0.tar.xz'
if((Get-FileHash $src).Hash -ne $hash){throw 'Unexpected Xiph source checksum'}
New-Item $Work -ItemType Directory -Force|Out-Null
$Work=(Resolve-Path -LiteralPath $Work).Path
# Python tarfile retains upstream paths while avoiding Windows bsdtar's UTF-8 path errors.
python -m tarfile -e $src $Work
if($LASTEXITCODE){throw 'FLAC source extraction failed'}
# Minimal packaging adaptation: keep the public DLL basename used by the DAIR Pro loader.
$cm=Join-Path $Work 'flac-1.5.0\src\libFLAC\CMakeLists.txt'
[IO.File]::AppendAllText($cm,"`nif(WIN32)`n    set_target_properties(FLAC PROPERTIES OUTPUT_NAME libFLAC)`nendif()`n",[Text.UTF8Encoding]::new($false))
$build=Join-Path $Work 'build'
& $CMake -S "$Work\flac-1.5.0" -B $build -G 'Visual Studio 17 2022' -A x64 -T 'version=14.44.35207' "-DCMAKE_SYSTEM_VERSION=10.0.26100.0" "-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreadedDLL" -DBUILD_SHARED_LIBS=ON -DBUILD_PROGRAMS=ON -DBUILD_CXXLIBS=OFF -DWITH_OGG=OFF -DENABLE_MULTITHREADING=OFF -DBUILD_TESTING=OFF -DBUILD_EXAMPLES=OFF -DBUILD_DOCS=OFF -DINSTALL_MANPAGES=OFF
if($LASTEXITCODE){throw 'FLAC configuration failed'}
& $CMake --build $build --config Release --target flacapp
if($LASTEXITCODE){throw 'FLAC compilation failed'}
$out=Join-Path $Work 'Release'
New-Item $out -ItemType Directory -Force|Out-Null
foreach($n in 'flac.exe','libFLAC.dll'){Copy-Item "$build\objs\Release\$n" (Join-Path $out $n) -Force}
Get-FileHash "$out\flac.exe","$out\libFLAC.dll" |Format-List Hash,Path

