param(
    [string]$Version = ""
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\SoGs\SoGs.csproj'
$dist = Join-Path $root 'dist'

if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$csprojXml = Get-Content $proj
    $Version = ($csprojXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
}

$userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
$dotnet = if (Test-Path $userDotnet) { $userDotnet } else { 'dotnet' }

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'

$localNuget = Join-Path $root '.superpowers\nuget-cache'
$useNoRestore = ($env:GITHUB_ACTIONS -ne 'true') -and (Test-Path $localNuget)
if (Test-Path $localNuget) { $env:NUGET_PACKAGES = $localNuget }

Write-Output "=== Publishing SoG's v$Version Lightweight (Framework-Dependent) ==="
$lightDir = Join-Path $dist 'SoGs-Lightweight'
if (Test-Path $lightDir) { Remove-Item $lightDir -Recurse -Force }
$lightArgs = @(
    'publish', $proj, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false',
    '-p:PublishSingleFile=true', "-p:SoGsEdition=Lightweight", "-p:Version=$Version",
    '-p:DebugType=none', '-p:UseSharedCompilation=false', '/nr:false', '-m:1', '-o', $lightDir
)
if ($useNoRestore) { $lightArgs += '--no-restore' }
& $dotnet @lightArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Output "=== Publishing SoG's v$Version Portable (Self-Contained, Low-RAM Uncompressed + Zip) ==="
$portDir = Join-Path $dist 'SoGs-Portable'
if (Test-Path $portDir) { Remove-Item $portDir -Recurse -Force }
# Keep EnableCompressionInSingleFile=false so .NET avoids decompressing WPF into private RAM (~106 MB vs ~192 MB),
# and distribute as Portable.zip (~64 MB download) for the best of both worlds.
$portArgs = @(
    'publish', $proj, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=false', "-p:SoGsEdition=Portable", "-p:Version=$Version",
    '-p:DebugType=none', '-p:UseSharedCompilation=false', '/nr:false', '-m:1', '-o', $portDir
)
if ($useNoRestore) { $portArgs += '--no-restore' }
& $dotnet @portArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$releaseDir = Join-Path $dist 'release'
if (Test-Path $releaseDir) { Remove-Item $releaseDir -Recurse -Force }
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

$lightExe = Get-Item (Join-Path $lightDir 'SoGs.exe')
$portExe = Get-Item (Join-Path $portDir 'SoGs.exe')

$lightReleaseName = "SoGs-v$Version-Lightweight.exe"
$portReleaseZipName = "SoGs-v$Version-Portable.zip"
$lightReleasePath = Join-Path $releaseDir $lightReleaseName
$portReleaseZipPath = Join-Path $releaseDir $portReleaseZipName

Copy-Item $lightExe.FullName $lightReleasePath -Force
$zip = [System.IO.Compression.ZipFile]::Open($portReleaseZipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $portExe.FullName, 'SoGs.exe', [System.IO.Compression.CompressionLevel]::Optimal)
} finally {
    $zip.Dispose()
}

$lightHash = (Get-FileHash $lightReleasePath -Algorithm SHA256).Hash
$portZipHash = (Get-FileHash $portReleaseZipPath -Algorithm SHA256).Hash
$sumsPath = Join-Path $releaseDir "SHA256SUMS-v$Version.txt"

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$sumsContent = "$portZipHash  $portReleaseZipName`n$lightHash  $lightReleaseName`n"
[System.IO.File]::WriteAllText($sumsPath, $sumsContent, $utf8NoBom)

$portZip = Get-Item $portReleaseZipPath
Write-Output ("Lightweight:  {0} ({1:N2} MB) SHA256={2}" -f $lightReleasePath, ($lightExe.Length / 1MB), $lightHash)
Write-Output ("Portable Zip: {0} ({1:N2} MB) SHA256={2}" -f $portReleaseZipPath, ($portZip.Length / 1MB), $portZipHash)
Write-Output ("Checksums:    {0}" -f $sumsPath)
