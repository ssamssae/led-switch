<#
.SYNOPSIS
    Turns off the RGB lighting of PC parts with OpenRGB, now or at every
    log on and wake from sleep.

.DESCRIPTION
    led-off.ps1 asks OpenRGB which lighting devices it can see, picks a
    "lights off" command for each PC part, and sends all commands in one
    OpenRGB call.

      * A part that has an "Off" mode gets "Off".
      * An MSI graphics card on OpenRGB's first MSI GPU controller gets
        Direct + black (000000) + brightness 0, because "Off" sends nothing
        to these cards (OpenRGB issue #4260).
      * A part without "Off" gets Direct or Static + black.
      * A part with none of these modes is skipped and written to the log.

    PC parts = Motherboard, DRAM, GPU, Cooler, LED Strip, Storage, Case.
    Keyboards, mice, headsets, room lights and other devices are not changed
    unless you add -AllDevices.

    The script never sends a mode that the device does not list. OpenRGB
    switches a device to its first mode when it gets an unknown mode name,
    and the first mode is often a lit effect.

    -Install copies this script to %LOCALAPPDATA%\LedOff and registers the
    scheduled task "LED Off (OpenRGB)". The task runs 30 seconds after you
    log on and 15 seconds after the PC wakes from sleep. Run -Install from
    an administrator PowerShell if OpenRGB needs administrator rights for
    your RAM or motherboard (SMBus devices). Graphics cards and USB
    lighting controllers usually work without them.

    This script does not install OpenRGB or drivers. It does not change
    OpenRGB settings or profiles.

.EXAMPLE
    .\led-off.ps1 -DryRun
    Shows the devices and the OpenRGB command. Changes nothing.

.EXAMPLE
    .\led-off.ps1
    Turns the lights of PC parts off now.

.EXAMPLE
    .\led-off.ps1 -Install -OpenRGBPath "C:\Tools\OpenRGB\OpenRGB.exe"
    Turns the lights off now and after every log on and wake.

.EXAMPLE
    .\led-off.ps1 -Uninstall
    Removes the scheduled task and %LOCALAPPDATA%\LedOff.

.NOTES
    License: MIT. OpenRGB is a separate program (GPL-2.0-or-later,
    https://openrgb.org). This script only runs it.
#>
[CmdletBinding()]
param(
    [switch]$Install,
    [switch]$Uninstall,
    [switch]$DryRun,
    [switch]$AllDevices,
    [string]$OpenRGBPath,
    [ValidateRange(1, 10)][int]$Retries = 4,
    [ValidateRange(1, 120)][int]$RetryDelaySeconds = 15
)

Set-StrictMode -Version 3
$ErrorActionPreference = 'Stop'

$TaskName        = 'LED Off (OpenRGB)'
$DataDir         = Join-Path $env:LOCALAPPDATA 'LedOff'
$LogFile         = Join-Path $DataDir 'led-off.log'
$ConfigFile      = Join-Path $DataDir 'config.json'
$InstalledScript = Join-Path $DataDir 'led-off.ps1'
$PartTypes       = @('Motherboard', 'DRAM', 'GPU', 'Cooler', 'LED Strip', 'Storage', 'Case')
$MsiGpuV2Desc    = 'MSI GPU V2 Device'
$BlackArgs       = @('--color', '000000', '--brightness', '0')

function Write-Log {
    param([string]$Message)
    $line = '{0} {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    Write-Host $line
    $paths = @($LogFile)
    if ($env:TEMP) { $paths += (Join-Path $env:TEMP 'led-off.log') }
    foreach ($path in $paths) {
        try {
            $dir = Split-Path -Parent $path
            if (-not (Test-Path -LiteralPath $dir)) {
                New-Item -ItemType Directory -Path $dir -Force | Out-Null
            }
            if ((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).Length -gt 512KB)) {
                Move-Item -LiteralPath $path -Destination "$path.old" -Force
            }
            Add-Content -LiteralPath $path -Value $line -Encoding UTF8
            return
        } catch {
            # Try the next log location.
        }
    }
}

function Test-Admin {
    $identity  = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-SavedConfig {
    if (-not (Test-Path -LiteralPath $ConfigFile)) { return $null }
    try {
        return (Get-Content -LiteralPath $ConfigFile -Raw | ConvertFrom-Json)
    } catch {
        Write-Log "Cannot read $ConfigFile. Using defaults."
        return $null
    }
}

function Get-ConfigValue {
    param($Config, [string]$Name)
    if ($null -eq $Config) { return $null }
    $property = $Config.PSObject.Properties[$Name]
    if ($property) { return $property.Value }
    return $null
}

function Find-OpenRGB {
    param($Config)
    if ($OpenRGBPath) {
        if (Test-Path -LiteralPath $OpenRGBPath -PathType Leaf) {
            return (Resolve-Path -LiteralPath $OpenRGBPath).Path
        }
        throw "OpenRGB.exe not found at: $OpenRGBPath"
    }
    $saved = Get-ConfigValue $Config 'OpenRGBPath'
    if ($saved -and (Test-Path -LiteralPath $saved -PathType Leaf)) { return $saved }
    $command = Get-Command 'OpenRGB.exe' -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $candidates = @()
    if ($env:ProgramFiles)        { $candidates += (Join-Path $env:ProgramFiles 'OpenRGB\OpenRGB.exe') }
    if (${env:ProgramFiles(x86)}) { $candidates += (Join-Path ${env:ProgramFiles(x86)} 'OpenRGB\OpenRGB.exe') }
    if ($env:LOCALAPPDATA)        { $candidates += (Join-Path $env:LOCALAPPDATA 'Programs\OpenRGB\OpenRGB.exe') }
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    throw 'OpenRGB.exe not found. Install OpenRGB from https://openrgb.org, or run again with -OpenRGBPath "C:\path\to\OpenRGB.exe".'
}

function ConvertTo-ArgumentLine {
    param([string[]]$Arguments)
    $quoted = foreach ($argument in $Arguments) {
        if ($argument -match '[\s"]') { '"' + ($argument -replace '"', '\"') + '"' } else { $argument }
    }
    return ($quoted -join ' ')
}

$DetachedSource = @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class LedOffDetached {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO {
        public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
        public int dwX; public int dwY; public int dwXSize; public int dwYSize;
        public int dwXCountChars; public int dwYCountChars; public int dwFillAttribute; public int dwFlags;
        public short wShowWindow; public short cbReserved2; public IntPtr lpReserved2;
        public IntPtr hStdInput; public IntPtr hStdOutput; public IntPtr hStdError;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr hProcess; public IntPtr hThread; public int dwProcessId; public int dwThreadId; }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit,
        uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    public static int Run(string commandLine, uint timeoutMs) {
        STARTUPINFO si = new STARTUPINFO();
        si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
        PROCESS_INFORMATION pi;
        const uint DETACHED_PROCESS = 0x00000008;
        if (!CreateProcess(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false,
                           DETACHED_PROCESS, IntPtr.Zero, null, ref si, out pi)) {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        try {
            if (WaitForSingleObject(pi.hProcess, timeoutMs) != 0) { return -2; }
            uint code; GetExitCodeProcess(pi.hProcess, out code); return (int)code;
        } finally { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
    }
}
'@

function Invoke-OpenRGB {
    param([string]$Exe, [string[]]$Arguments, [int]$TimeoutSeconds = 180)
    if (-not ('LedOffDetached' -as [type])) { Add-Type -TypeDefinition $DetachedSource }
    # OpenRGB for Windows is a GUI program. When its parent has a console, it writes to that
    # console screen and a normal redirect stays empty. A cmd.exe started without a console
    # (DETACHED_PROCESS) makes OpenRGB keep the redirected output file.
    $outFile = [IO.Path]::GetTempFileName()
    try {
        $line = 'cmd.exe /d /s /c ""' + $Exe + '" ' + (ConvertTo-ArgumentLine $Arguments) + ' > "' + $outFile + '" 2>&1"'
        $code = [LedOffDetached]::Run($line, [uint32]($TimeoutSeconds * 1000))
        $text = Get-Content -LiteralPath $outFile -Raw -ErrorAction SilentlyContinue
        if ($null -eq $text) { $text = '' }
        if ($code -eq -2) { Write-Log "OpenRGB did not finish in $TimeoutSeconds s." }
        return [pscustomobject]@{ ExitCode = $code; Output = $text }
    } finally {
        Remove-Item -LiteralPath $outFile -Force -ErrorAction SilentlyContinue
    }
}

function ConvertFrom-DeviceList {
    param([string]$Text)
    $devices = New-Object System.Collections.Generic.List[object]
    $current = $null
    foreach ($line in ($Text -split "`r?`n")) {
        if ($line -match '^(\d+): (.+?)\s*$') {
            $current = [pscustomobject]@{
                Index = [int]$Matches[1]; Name = $Matches[2]; Type = ''; Description = ''; Modes = @()
            }
            $devices.Add($current)
        } elseif ($current -and $line -match '^\s+Type:\s+(.+?)\s*$') {
            $current.Type = $Matches[1]
        } elseif ($current -and $line -match '^\s+Description:\s+(.+?)\s*$') {
            $current.Description = $Matches[1]
        } elseif ($current -and $line -match '^\s+Modes:(.*)$') {
            $tokens = [regex]::Matches($Matches[1], "\[?'[^']*'\]?|\S+")
            $current.Modes = @($tokens | ForEach-Object { $_.Value.Trim('[', ']').Trim("'") })
        }
    }
    return $devices.ToArray()
}

function Get-DeviceList {
    param([string]$Exe)
    for ($attempt = 1; $attempt -le $Retries; $attempt++) {
        # OpenRGB 1.0 prints modes with --list-detailed. Older builds print them with --list-devices.
        foreach ($listOption in @('--list-detailed', '--list-devices')) {
            $result    = Invoke-OpenRGB -Exe $Exe -Arguments @($listOption)
            $devices   = @(ConvertFrom-DeviceList $result.Output)
            $withModes = @($devices | Where-Object { $_.Modes.Count -gt 0 })
            if ($withModes.Count -gt 0) { return $devices }
        }
        if ($attempt -lt $Retries) {
            Write-Log "No lighting devices with modes found (try $attempt of $Retries). Waiting $RetryDelaySeconds s."
            Start-Sleep -Seconds $RetryDelaySeconds
        }
    }
    return
}

function Test-HasMode {
    param($Device, [string]$Mode)
    return [bool](@($Device.Modes) | Where-Object { $_ -ieq $Mode } | Select-Object -First 1)
}

function Get-OffPlan {
    param($Device)
    $isMsiGpuV1 = ($Device.Type -ieq 'GPU') -and ($Device.Name -match '(?i)\bMSI\b') -and ($Device.Description -ne $MsiGpuV2Desc)
    if ($isMsiGpuV1 -and (Test-HasMode $Device 'Direct')) {
        return @{ Reason    = 'MSI GPU: Off sends nothing (OpenRGB #4260). Using Direct + black + brightness 0.'
                  Arguments = @('--mode', 'Direct') + $BlackArgs }
    }
    if (Test-HasMode $Device 'Off') {
        return @{ Reason = 'Off mode.'; Arguments = @('--mode', 'Off') }
    }
    if (Test-HasMode $Device 'Direct') {
        return @{ Reason = 'No Off mode. Using Direct + black.'; Arguments = @('--mode', 'Direct') + $BlackArgs }
    }
    if (Test-HasMode $Device 'Static') {
        return @{ Reason = 'No Off mode. Using Static + black.'; Arguments = @('--mode', 'Static') + $BlackArgs }
    }
    return $null
}

function Invoke-LightsOff {
    $config     = Get-SavedConfig
    $includeAll = [bool]$AllDevices -or [bool](Get-ConfigValue $config 'AllDevices')
    $exe        = Find-OpenRGB $config
    $version    = ((Invoke-OpenRGB -Exe $exe -Arguments @('--version')).Output -split "`r?`n" |
                   Where-Object { $_ -match 'OpenRGB' } | Select-Object -First 1)
    Write-Log "OpenRGB: $exe ($version)"
    if (-not (Test-Admin)) {
        Write-Log 'Not running as administrator. OpenRGB may not see RAM and some motherboard lighting.'
    }
    $devices = @(Get-DeviceList -Exe $exe)
    if ($devices.Count -eq 0) {
        Write-Log 'OpenRGB listed no lighting devices with modes. Nothing changed.'
        return 2
    }

    # Pass 1: one decision per device name (devices with the same name are the same model).
    $plans = @{}
    foreach ($device in $devices) {
        if ($plans.ContainsKey($device.Name)) { continue }
        $plans[$device.Name] = $null
        if (-not $includeAll -and ($PartTypes -notcontains $device.Type)) {
            Write-Log ("Skip  [{0}] {1} ({2}) - not a PC part. Add -AllDevices to include it." -f $device.Index, $device.Name, $device.Type)
            continue
        }
        $plan = Get-OffPlan $device
        if (-not $plan) {
            Write-Log ("Skip  [{0}] {1} ({2}) - no Off, Direct or Static mode. Modes: {3}" -f $device.Index, $device.Name, $device.Type, ($device.Modes -join ', '))
            continue
        }
        Write-Log ("Plan  [{0}] {1} ({2}) - {3}" -f $device.Index, $device.Name, $device.Type, $plan.Reason)
        $plans[$device.Name] = $plan
    }

    # Pass 2: build one OpenRGB call. "--device" matches part of a name, and a name that starts
    # with a digit is read as a device number. Shorter names go first, so a longer name that was
    # also matched gets its own command last. A name that also matches a device we must not
    # touch, or that starts with a digit, is selected by its number instead.
    $arguments = @()
    $planned   = 0
    $ordered   = @($plans.Keys | Where-Object { $null -ne $plans[$_] } | Sort-Object { $_.Length }, { $_ })
    foreach ($name in $ordered) {
        $plan    = $plans[$name]
        $lower   = $name.ToLowerInvariant()
        $byIndex = ($name -match '^\d')
        foreach ($other in $devices) {
            if (($other.Name -ne $name) -and ($null -eq $plans[$other.Name]) -and $other.Name.ToLowerInvariant().Contains($lower)) {
                $byIndex = $true
            }
        }
        if ($byIndex) {
            foreach ($same in @($devices | Where-Object { $_.Name -eq $name })) {
                $arguments += @('--device', [string]$same.Index) + $plan.Arguments
            }
        } else {
            $arguments += @('--device', $name) + $plan.Arguments
        }
        $planned++
    }
    if ($planned -eq 0) {
        Write-Log 'No PC part has a mode this script can use. Nothing changed.'
        return 2
    }

    Write-Log ('Command: "{0}" {1}' -f $exe, (ConvertTo-ArgumentLine $arguments))
    if ($DryRun) {
        Write-Log 'Dry run. Nothing changed.'
        return 0
    }
    $result = Invoke-OpenRGB -Exe $exe -Arguments $arguments
    $errors = @(($result.Output -split "`r?`n") | Where-Object { $_ -match '^\s*Error' })
    foreach ($line in $errors) { Write-Log "OpenRGB: $line" }
    Write-Log ("Done. OpenRGB exit code {0}, parts {1}, error lines {2}." -f $result.ExitCode, $planned, $errors.Count)
    if ($result.ExitCode -ne 0 -or $errors.Count -gt 0) { return 1 }
    return 0
}

function Get-TaskXml {
    param([string]$UserId, [string]$ScriptPath, [string]$RunLevel)
    $user   = [Security.SecurityElement]::Escape($UserId)
    $script = [Security.SecurityElement]::Escape($ScriptPath)
    $query  = [Security.SecurityElement]::Escape(
        "<QueryList><Query Id=`"0`" Path=`"System`"><Select Path=`"System`">*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]</Select></Query></QueryList>")
    return @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Turns off the RGB lighting of PC parts with OpenRGB after log on and after wake. Made by led-off.ps1.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>$user</UserId>
      <Delay>PT30S</Delay>
    </LogonTrigger>
    <EventTrigger>
      <Enabled>true</Enabled>
      <Subscription>$query</Subscription>
      <Delay>PT15S</Delay>
    </EventTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$user</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>$RunLevel</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
    <Hidden>true</Hidden>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>powershell.exe</Command>
      <Arguments>-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "$script"</Arguments>
    </Exec>
  </Actions>
</Task>
"@
}

function Install-LedOff {
    $exe = Find-OpenRGB (Get-SavedConfig)
    New-Item -ItemType Directory -Path $DataDir -Force | Out-Null
    if ($PSCommandPath -and ($PSCommandPath -ne $InstalledScript)) {
        Copy-Item -LiteralPath $PSCommandPath -Destination $InstalledScript -Force
    }
    if (-not (Test-Path -LiteralPath $InstalledScript -PathType Leaf)) {
        throw 'Save led-off.ps1 as a file and run it from that file for -Install.'
    }
    @{ OpenRGBPath = $exe; AllDevices = [bool]$AllDevices } | ConvertTo-Json | Set-Content -LiteralPath $ConfigFile -Encoding UTF8
    if (Test-Admin) {
        $runLevel = 'HighestAvailable'
    } else {
        $runLevel = 'LeastPrivilege'
        Write-Log 'Installing without administrator rights. The task cannot reach RAM and some motherboard lighting.'
    }
    $userId = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $xml    = Get-TaskXml -UserId $userId -ScriptPath $InstalledScript -RunLevel $runLevel
    Register-ScheduledTask -TaskName $TaskName -Xml $xml -Force | Out-Null
    Write-Log "Installed task '$TaskName' for $userId ($runLevel). Script: $InstalledScript"
    return (Invoke-LightsOff)
}

function Uninstall-LedOff {
    if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
        Write-Host "Removed task '$TaskName'."
    }
    if (Test-Path -LiteralPath $DataDir) {
        Remove-Item -LiteralPath $DataDir -Recurse -Force
        Write-Host "Removed $DataDir."
    }
    Write-Host 'Lights stay as they are now. Use OpenRGB to turn them back on.'
    return 0
}

try {
    if ($Install -and $Uninstall) { throw 'Use -Install or -Uninstall, not both.' }
    if ($Uninstall)   { $code = Uninstall-LedOff }
    elseif ($Install) { $code = Install-LedOff }
    else              { $code = Invoke-LightsOff }
    exit $code
} catch {
    Write-Log "Failed: $($_.Exception.Message)"
    exit 1
}
