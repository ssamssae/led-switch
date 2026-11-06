param([Parameter(Mandatory = $true)][string]$Version)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$dotnet = $env:DOTNET
if ([string]::IsNullOrWhiteSpace($dotnet)) {
    $dotnet = 'C:\Users\USER\AppData\Local\Microsoft\dotnet\dotnet.exe'
}

$openLock = Get-Content -LiteralPath (Join-Path $root 'build\openrgb.lock.json') -Raw | ConvertFrom-Json
$openZip = Join-Path $root '.cache\OpenRGB_1.1_Windows_64_8e16de2.zip'
if (-not (Test-Path -LiteralPath $openZip)) { throw 'OpenRGB zip is not in .cache' }
$openHash = (Get-FileHash -LiteralPath $openZip -Algorithm SHA256).Hash.ToLowerInvariant()
if ($openHash -ne $openLock.sha256.ToLowerInvariant()) { throw 'OpenRGB zip hash does not match the lock' }

$pawnLock = Get-Content -LiteralPath (Join-Path $root 'build\pawnio.lock.json') -Raw | ConvertFrom-Json
$pawnExe = Join-Path $root '.cache\PawnIO_setup.exe'
if (-not (Test-Path -LiteralPath $pawnExe)) { throw 'PawnIO setup is not in .cache' }
$pawnHash = (Get-FileHash -LiteralPath $pawnExe -Algorithm SHA256).Hash.ToLowerInvariant()
if ($pawnHash -ne $pawnLock.sha256.ToLowerInvariant()) { throw 'PawnIO setup hash does not match the lock' }

$source = Join-Path $root '.cache\OpenRGB-1.1-source.tar.gz'
if (-not (Test-Path -LiteralPath $source)) { throw 'OpenRGB source archive is not in .cache' }
$sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
if ($sourceHash -ne $openLock.sourceSha256.ToLowerInvariant()) { throw 'OpenRGB source hash does not match the lock' }

$publish = Join-Path $root '.cache\publish'
if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
& $dotnet publish (Join-Path $root 'src\LEDSwitch\LEDSwitch.csproj') -c Release -o $publish --nologo
if ($LASTEXITCODE -ne 0) { throw "publish failed ($LASTEXITCODE)" }

$stageRoot = Join-Path $root '.cache\stage'
$stage = Join-Path $stageRoot 'LED Switch'
if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -Path (Join-Path $publish '*') -Destination $stage -Recurse -Force

$openExtract = Join-Path $root '.cache\openrgb-extract'
if (Test-Path -LiteralPath $openExtract) { Remove-Item -LiteralPath $openExtract -Recurse -Force }
[System.IO.Compression.ZipFile]::ExtractToDirectory($openZip, $openExtract)
$openDir = Join-Path $openExtract 'OpenRGB Windows 64-bit'
if (-not (Test-Path -LiteralPath (Join-Path $openDir 'OpenRGB.exe'))) { throw 'OpenRGB.exe missing in the original zip' }
Copy-Item -LiteralPath $openDir -Destination (Join-Path $stage 'OpenRGB') -Recurse -Force
# LED 스위치는 OpenRGB 를 화면 없이 띄우므로 DirectX 컴파일러 DLL 을 넣지 않는다.
Remove-Item -LiteralPath (Join-Path $stage 'OpenRGB\dxcompiler.dll'), (Join-Path $stage 'OpenRGB\dxil.dll') -Force

Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $stage 'LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination (Join-Path $stage 'THIRD-PARTY-NOTICES.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'packaging\README.txt') -Destination (Join-Path $stage 'README.txt') -Force
New-Item -ItemType Directory -Path (Join-Path $stage 'PawnIO') | Out-Null
Copy-Item -LiteralPath $pawnExe -Destination (Join-Path $stage 'PawnIO\PawnIO_setup.exe') -Force

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$zip = Join-Path $dist ("LED-Switch-" + $Version + "-win-x64.zip")
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $prefix = $stageRoot.TrimEnd('\') + '\'
    Get-ChildItem -LiteralPath $stageRoot -Recurse -File | ForEach-Object {
        if ($_.Extension -eq '.pdb') { return }
        if (-not $_.FullName.StartsWith($prefix)) { throw 'staged file is outside the stage' }
        $rel = $_.FullName.Substring($prefix.Length) -replace '\\', '/'
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $rel)
    }
}
finally { $archive.Dispose() }

$shippedSource = Join-Path $dist 'OpenRGB-1.1-source.tar.gz'
Copy-Item -LiteralPath $source -Destination $shippedSource -Force
$sums = Join-Path $dist 'SHA256SUMS.txt'
$zipSum = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$sourceSum = (Get-FileHash -LiteralPath $shippedSource -Algorithm SHA256).Hash.ToLowerInvariant()
@(
    "$zipSum  $(Split-Path -Leaf $zip)",
    "$sourceSum  OpenRGB-1.1-source.tar.gz"
) | Set-Content -LiteralPath $sums -Encoding ascii
Write-Output $zip
