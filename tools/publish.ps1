$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\SoGs\SoGs.csproj'
$dist = Join-Path $root 'dist'

$userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
$dotnet = if (Test-Path $userDotnet) { $userDotnet } else { 'dotnet' }

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'

$localNuget = Join-Path $root '.superpowers\nuget-cache'
if (Test-Path $localNuget) { $env:NUGET_PACKAGES = $localNuget }

Write-Output "=== Publishing SoG's Lightweight (Framework-Dependent) ==="
$lightDir = Join-Path $dist 'SoGs-Lightweight'
if (Test-Path $lightDir) { Remove-Item $lightDir -Recurse -Force }
& $dotnet publish $proj -c Release -r win-x64 --self-contained false --no-restore `
    -p:PublishSingleFile=true -p:DebugType=none -p:UseSharedCompilation=false /nr:false -m:1 `
    -o $lightDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Output "=== Publishing SoG's Portable (Self-Contained Single-File for Friends) ==="
$portDir = Join-Path $dist 'SoGs-Portable'
if (Test-Path $portDir) { Remove-Item $portDir -Recurse -Force }
& $dotnet publish $proj -c Release -r win-x64 --self-contained true --no-restore `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none `
    -p:UseSharedCompilation=false /nr:false -m:1 `
    -o $portDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$lightExe = Get-Item (Join-Path $lightDir 'SoGs.exe')
$portExe = Get-Item (Join-Path $portDir 'SoGs.exe')
$lightHash = (Get-FileHash $lightExe.FullName -Algorithm SHA256).Hash
$portHash = (Get-FileHash $portExe.FullName -Algorithm SHA256).Hash
Write-Output ("Lightweight: {0} ({1:N2} MB) SHA256={2}" -f $lightExe.FullName, ($lightExe.Length / 1MB), $lightHash)
Write-Output ("Portable:    {0} ({1:N2} MB) SHA256={2}" -f $portExe.FullName, ($portExe.Length / 1MB), $portHash)
