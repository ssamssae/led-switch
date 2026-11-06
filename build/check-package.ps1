param([Parameter(Mandatory = $true)][string]$ZipPath)

$ErrorActionPreference = 'Stop'
function Fail([string]$Reason) {
    Write-Output "PACKAGE FAIL $Reason"
    exit 1
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not (Test-Path -LiteralPath $ZipPath)) { Fail 'missing zip' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
function Open-Zip([string]$Path) {
    return [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Path).Path)
}
function Error-Name($Record) {
    $error = $Record.Exception
    while ($null -ne $error.InnerException) { $error = $error.InnerException }
    return $error.GetType().Name
}
function Entry-Name($Entry) { return ($Entry.FullName -replace '\\', '/') }
function Hash-Entry($Entry) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $stream = $Entry.Open()
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}

$lockPath = Join-Path $root 'build\openrgb.lock.json'
$lock = Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json
$original = Join-Path $root '.cache\OpenRGB_1.1_Windows_64_8e16de2.zip'
if (-not (Test-Path -LiteralPath $original)) { Fail 'missing original OpenRGB zip' }
$originalZipHash = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash.ToLowerInvariant()
if ($originalZipHash -ne $lock.sha256.ToLowerInvariant()) { Fail 'OpenRGB zip hash' }

try { $package = Open-Zip $ZipPath }
catch { Fail ("unreadable zip " + (Error-Name $_)) }
try { $source = Open-Zip $original }
catch { $package.Dispose(); Fail ("unreadable zip " + (Error-Name $_)) }
try {
    foreach ($entry in $package.Entries) {
        if ($entry.FullName.Contains('\')) { Fail 'backslash-entry' }
        $entryName = Entry-Name $entry
        if ($entryName -match '(^|/)(dxcompiler|dxil)\.dll$') { Fail 'dxc-present' }
    }
    $names = @($package.Entries | ForEach-Object { Entry-Name $_ })
    foreach ($required in @(
            'LED Switch/LEDSwitch.exe',
            'LED Switch/OpenRGB/OpenRGB.exe',
            'LED Switch/LICENSE.txt',
            'LED Switch/THIRD-PARTY-NOTICES.txt',
            'LED Switch/README.txt')) {
        if ($names -notcontains $required) { Fail "missing $required" }
    }
    $skip = @('dxcompiler.dll', 'dxil.dll')
    foreach ($entry in $source.Entries) {
        $sourceName = Entry-Name $entry
        if (-not $sourceName.StartsWith('OpenRGB Windows 64-bit/')) { continue }
        if ($sourceName.EndsWith('/')) { continue }
        $rel = $sourceName.Substring('OpenRGB Windows 64-bit/'.Length)
        $leaf = [System.IO.Path]::GetFileName($rel)
        if ($skip -contains $leaf) { continue }
        $want = 'LED Switch/OpenRGB/' + ($rel -replace '\\', '/')
        $got = $package.Entries | Where-Object { (Entry-Name $_) -eq $want } | Select-Object -First 1
        if ($null -eq $got) { Fail "missing $want" }
        if ((Hash-Entry $got) -ne (Hash-Entry $entry)) { Fail "hash $want" }
    }
}
finally { $package.Dispose(); $source.Dispose() }
Write-Output 'PACKAGE OK'
exit 0
