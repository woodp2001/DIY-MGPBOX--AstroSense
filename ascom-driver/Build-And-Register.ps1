<#
.SYNOPSIS
    Builds ASCOM.TenMicronReset.Switch.exe using Windows' built-in .NET Framework 4.x compiler (no Visual Studio required)
    and optionally registers the COM Local Server with ASCOM.

.EXAMPLE
    .\Build-And-Register.ps1
    .\Build-And-Register.ps1 -Register
    .\Build-And-Register.ps1 -Platform6 -Register
#>
param(
    [switch]$Register,
    [switch]$Platform6,
    [switch]$Standalone
)

$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) {
    throw "Could not find .NET Framework 4.x csc.exe."
}

# Locate installed ASCOM Platform interface assemblies
$searchRoots = @(
    "C:\Program Files (x86)\Common Files\ASCOM\Interface",
    "C:\Program Files\Common Files\ASCOM\Interface",
    "C:\Program Files (x86)\ASCOM\Platform 7 Developer Components\Components\Platform7",
    "C:\Program Files (x86)\ASCOM\Platform 6 Developer Components\Components\Platform6"
)

$ascomDir = $null
if (-not $Standalone) {
    foreach ($dir in $searchRoots) {
        if ((Test-Path "$dir\ASCOM.DeviceInterfaces.dll") -and (Test-Path "$dir\ASCOM.Utilities.dll")) {
            $ascomDir = $dir
            break
        }
    }
}

if (-not $ascomDir) {
    $Standalone = $true
    Write-Host "ASCOM Platform not detected — building in Standalone Windows Mode (zero ASCOM dependencies)." -ForegroundColor Yellow
}

$srcDir = Join-Path $PSScriptRoot "ASCOM.TenMicronReset.Switch"
$outDir = Join-Path $srcDir "bin\Release"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outExe = Join-Path $outDir "ASCOM.TenMicronReset.Switch.exe"

$sources = @(
    (Join-Path $srcDir "AscomCompat.cs"),
    (Join-Path $srcDir "Program.cs"),
    (Join-Path $srcDir "LocalServer.cs"),
    (Join-Path $srcDir "ReferenceCountedObject.cs"),
    (Join-Path $srcDir "SharedHardware.cs"),
    (Join-Path $srcDir "TenMicronMountSync.cs"),
    (Join-Path $srcDir "SwitchDriver.cs"),
    (Join-Path $srcDir "ObservingConditionsDriver.cs"),
    (Join-Path $srcDir "MonitorDashboardForm.cs"),
    (Join-Path $srcDir "SetupDialogForm.cs"),
    (Join-Path $srcDir "Properties\AssemblyInfo.cs")
)

$iconPath = Join-Path $srcDir "astrosense.ico"

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu32bitpreferred",
    "/out:$outExe",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll"
)
if (Test-Path $iconPath) {
    $argsList += "/win32icon:$iconPath"
}

if ($Standalone) {
    $argsList += "/define:STANDALONE_NO_ASCOM"
    Write-Host "Building Standalone Windows Dashboard (no ASCOM Platform required) ..." -ForegroundColor Cyan
} elseif (-not $Platform6) {
    $argsList += "/r:$ascomDir\ASCOM.DeviceInterfaces.dll"
    $argsList += "/r:$ascomDir\ASCOM.Exceptions.dll"
    $argsList += "/r:$ascomDir\ASCOM.Utilities.dll"
    $argsList += "/define:ASCOM_PLATFORM_7"
    Write-Host "Building for ASCOM Platform 7 (ISwitchV3) using $ascomDir ..." -ForegroundColor Cyan
} else {
    $argsList += "/r:$ascomDir\ASCOM.DeviceInterfaces.dll"
    $argsList += "/r:$ascomDir\ASCOM.Exceptions.dll"
    $argsList += "/r:$ascomDir\ASCOM.Utilities.dll"
    Write-Host "Building for ASCOM Platform 6 (ISwitchV2) using $ascomDir ..." -ForegroundColor Cyan
}

& $csc @argsList @sources
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $outExe" -ForegroundColor Green

if ($Register -and -not $Standalone) {
    Write-Host "Registering COM Local Server (requires Administrator)..." -ForegroundColor Yellow
    Start-Process -FilePath $outExe -ArgumentList "/regserver" -Verb RunAs -Wait
} elseif ($Register -and $Standalone) {
    Write-Host "Skipped COM registration (Standalone Mode — install ASCOM Platform first to register N.I.N.A. drivers)." -ForegroundColor Yellow
}
