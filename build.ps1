param([string]$InnoSetup, [string]$NuGetSource)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$output = Join-Path $root 'artifacts\publish'
$app = Join-Path $root 'src\DAIRPro\DAIRPro.csproj'
$lan = Join-Path $root 'src\LanHost\LanHost.csproj'
$feed = @()
if ($NuGetSource) { $feed = @('--source', $NuGetSource, '-p:NuGetAudit=false') }
& dotnet publish $app -c Release -r win-x64 --self-contained true -p:DAIRProEdition=Public -p:RestoreLockedMode=true -o $output @feed
if ($LASTEXITCODE) { throw 'DAIR Pro build failed' }
$models = New-Item -ItemType Directory -Path "$output\Models" -Force
Copy-Item -LiteralPath "$root\models\VibeEmbed" -Destination $models.FullName -Recurse -Force
$server = "$output\LanServer"
& dotnet publish $lan -c Release --no-self-contained -o $server @feed
if ($LASTEXITCODE) { throw 'Home-network host build failed' }
$dotnet = Split-Path ((Get-Command dotnet.exe).Source)
$vers = Get-ChildItem -LiteralPath "$dotnet\shared\Microsoft.AspNetCore.App" -Directory | Where-Object { $_.Name -match '^10\.\d+\.\d+$' -and (Test-Path "$dotnet\shared\Microsoft.NETCore.App\$($_.Name)") -and (Test-Path "$dotnet\host\fxr\$($_.Name)") } | Sort-Object { [version]$_.Name } -Descending
if (!$vers) { throw 'Install the .NET 10 x64 ASP.NET Core runtime and SDK first.' }
$ver = $vers[0].Name
$runtime = "$server\runtime"
foreach ($dir in @("host\fxr\$ver","shared\Microsoft.NETCore.App\$ver","shared\Microsoft.AspNetCore.App\$ver")) {
    $target = New-Item -ItemType Directory -Path "$runtime\$dir" -Force
    Copy-Item -Path "$dotnet\$dir\*" -Destination $target.FullName -Recurse -Force
}
foreach ($name in @('dotnet.exe','LICENSE.txt','ThirdPartyNotices.txt')) { Copy-Item -LiteralPath "$dotnet\$name" -Destination $runtime -Force }
Copy-Item -LiteralPath "$root\LICENSE" -Destination "$output\LICENSE.txt" -Force
Copy-Item -LiteralPath "$root\THIRD_PARTY_NOTICES.md" -Destination "$output\THIRD_PARTY_NOTICES.md" -Force
Copy-Item -LiteralPath "$root\installer\Windows-SDK-terms.txt" -Destination "$output\Licenses\Windows-SDK-terms.txt" -Force
if ($InnoSetup) {
    & $InnoSetup "/DSourceDir=$output" "$root\installer\DAIRPro-Public.iss"
    if ($LASTEXITCODE) { throw 'Installer build failed' }
}
Write-Output "Build complete: $output"