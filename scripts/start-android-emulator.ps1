<#
.SYNOPSIS
  Prepares this machine for the @mobile tests: sets ANDROID_HOME / JAVA_HOME, starts the Android emulator
  and waits until it has booted. Optionally runs the mobile tests afterwards.

.EXAMPLE
  .\scripts\start-android-emulator.ps1                 # start the emulator, leave it running
  .\scripts\start-android-emulator.ps1 -RunTests       # start it (if needed) and run the mobile tests
  .\scripts\start-android-emulator.ps1 -Persist        # also save ANDROID_HOME / JAVA_HOME for your user (new terminals)
  .\scripts\start-android-emulator.ps1 -Avd Pixel_8 -Headless

.NOTES
  Needs the Android SDK (platform-tools, emulator, build-tools, a system image) and an AVD; see apps/README.md.
  The emulator needs about 2.5 GB of free memory (2 GB virtual phone RAM + the emulator itself).
#>
[CmdletBinding()]
param(
    [string]$Avd = 'Pixel_6_API_34',
    [string]$SdkRoot = $(if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { Join-Path $env:LOCALAPPDATA 'Android\Sdk' }),
    [int]$BootTimeoutSec = 300,
    [switch]$Headless,      # no emulator window (good for CI / background runs)
    [switch]$RunTests,      # run the @mobile tests once the device is ready
    [switch]$Persist        # store ANDROID_HOME / JAVA_HOME as user environment variables
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent

function Fail($message) { Write-Host "ERROR: $message" -ForegroundColor Red; exit 1 }
function Info($message) { Write-Host "> $message" -ForegroundColor Cyan }

# ── 1. Tools and environment variables ─────────────────────────────────────────
$adb = Join-Path $SdkRoot 'platform-tools\adb.exe'
$emulator = Join-Path $SdkRoot 'emulator\emulator.exe'
if (-not (Test-Path $adb)) { Fail "adb not found at $adb. Install 'platform-tools' (see apps/README.md) or pass -SdkRoot." }
if (-not (Test-Path $emulator)) { Fail "emulator not found at $emulator. Install 'emulator' (see apps/README.md)." }
if (-not (Get-ChildItem (Join-Path $SdkRoot 'build-tools') -Filter aapt2.exe -Recurse -ErrorAction SilentlyContinue)) {
    Fail "Android build-tools are missing (Appium needs aapt2). Install them: sdkmanager `"build-tools;34.0.0`"."
}

$env:ANDROID_HOME = $SdkRoot
$env:ANDROID_SDK_ROOT = $SdkRoot
# JDK 17+ for Appium's Android tools: the SDK's own jdk folder if present, else the existing JAVA_HOME.
$sdkJdk = Join-Path $SdkRoot 'jdk'
if (Test-Path (Join-Path $sdkJdk 'bin\java.exe')) { $env:JAVA_HOME = $sdkJdk }
if (-not $env:JAVA_HOME) { Fail "JAVA_HOME is not set and no JDK was found in $sdkJdk. Install JDK 17+." }
$env:PATH = "$env:JAVA_HOME\bin;$SdkRoot\platform-tools;$SdkRoot\emulator;$env:PATH"
Info "ANDROID_HOME=$env:ANDROID_HOME"
Info "JAVA_HOME=$env:JAVA_HOME"

if ($Persist) {
    [Environment]::SetEnvironmentVariable('ANDROID_HOME', $env:ANDROID_HOME, 'User')
    [Environment]::SetEnvironmentVariable('ANDROID_SDK_ROOT', $env:ANDROID_SDK_ROOT, 'User')
    [Environment]::SetEnvironmentVariable('JAVA_HOME', $env:JAVA_HOME, 'User')
    Info 'Saved ANDROID_HOME, ANDROID_SDK_ROOT and JAVA_HOME for your user (applies to new terminals).'
}

# ── 2. Start the emulator unless a device is already connected ────────────────
function Get-Devices { & $adb devices | Select-Object -Skip 1 | Where-Object { $_ -match '\tdevice$' } }

& $adb start-server | Out-Null
if (Get-Devices) {
    Info "A device is already connected: $((Get-Devices) -join ', ')"
}
else {
    if (-not ((& $emulator -list-avds) -contains $Avd)) {
        Fail "AVD '$Avd' does not exist. Known: $((& $emulator -list-avds) -join ', '). Create one (apps/README.md) or pass -Avd."
    }

    $freeMb = [math]::Round((Get-CimInstance Win32_OperatingSystem).FreeVirtualMemory / 1024)
    Info "Free memory for new programs: $freeMb MB (the emulator needs about 2560 MB)"
    if ($freeMb -lt 2600) {
        Fail "Not enough free memory to start the emulator ($freeMb MB free). Close some programs (browsers, IDEs) and try again."
    }

    $emuArgs = @('-avd', $Avd, '-no-snapshot-save', '-no-boot-anim', '-no-audio', '-gpu', 'auto')
    if ($Headless) { $emuArgs += '-no-window' }
    $log = Join-Path $repoRoot 'TestResults\emulator.log'
    New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
    Info "Starting emulator '$Avd' (log: $log)"
    Start-Process -FilePath $emulator -ArgumentList $emuArgs -RedirectStandardOutput $log -RedirectStandardError "$log.err" -WindowStyle Hidden | Out-Null
}

# ── 3. Wait for boot ───────────────────────────────────────────────────────────
Info 'Waiting for Android to finish booting...'
$deadline = (Get-Date).AddSeconds($BootTimeoutSec)
do {
    $booted = (& $adb shell getprop sys.boot_completed 2>$null) -replace '\s', ''
    if ($booted -eq '1') { break }
    Start-Sleep -Seconds 3
} while ((Get-Date) -lt $deadline)
if ($booted -ne '1') { Fail "The device did not finish booting within $BootTimeoutSec s. See TestResults\emulator.log." }
Info "Device ready: $((Get-Devices) -join ', ')"

# ── 4. Optionally run the mobile tests ────────────────────────────────────────
if ($RunTests) {
    Info 'Running the @mobile tests...'
    Push-Location $repoRoot
    try { dotnet test tests/Framework.Tests --filter 'Category=mobile' }
    finally { Pop-Location }
    Info "Report: $(Join-Path $repoRoot 'TestResults\reporting-labs\index.html')"
    exit $LASTEXITCODE
}
