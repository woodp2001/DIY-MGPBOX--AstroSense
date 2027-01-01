<#
.SYNOPSIS
    Clean uninstaller for AstroSense Box (10Micron GM1000HPS V2 — Rev 1.2).
    Unregisters ASCOM COM Local Server, removes Desktop/Start Menu shortcuts,
    removes Add/Remove Programs registry entry, and deletes installed files.
#>
param(
    [switch]$Silent
)

$ErrorActionPreference = "Stop"

function Test-IsAdmin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $p  = New-Object Security.Principal.WindowsPrincipal($id)
    return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdmin)) {
    $argsList = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", "`"$PSCommandPath`"")
    if ($Silent) { $argsList += "-Silent" }
    Start-Process -FilePath "powershell.exe" -ArgumentList $argsList -Verb RunAs
    exit 0
}

Add-Type -AssemblyName System.Windows.Forms

$UninstallKey = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\AstroSenseBox"
$StartMenuDir = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\AstroSense Box"
$DesktopLink  = Join-Path ([Environment]::GetFolderPath("CommonDesktopDirectory")) "AstroSense Box.lnk"

$InstallDir = $PSScriptRoot
if (Test-Path $UninstallKey) {
    $regLoc = (Get-ItemProperty -Path $UninstallKey -Name "InstallLocation" -ErrorAction SilentlyContinue).InstallLocation
    if (-not [string]::IsNullOrWhiteSpace($regLoc)) { $InstallDir = $regLoc }
}

if (-not $Silent) {
    $ans = [System.Windows.Forms.MessageBox]::Show(
        "Uninstall AstroSense Box (ASCOM Switch & Weather Drivers + Live Monitor GUI)?`n`nInstall folder: $InstallDir",
        "Uninstall AstroSense Box",
        [System.Windows.Forms.MessageBoxButtons]::YesNo,
        [System.Windows.Forms.MessageBoxIcon]::Question,
        [System.Windows.Forms.MessageBoxDefaultButton]::Button2)
    if ($ans -ne [System.Windows.Forms.DialogResult]::Yes) { exit 0 }
}

# 1. Stop any running Local Server process
Get-Process -Name "ASCOM.TenMicronReset.Switch" -ErrorAction SilentlyContinue | ForEach-Object {
    try { $_.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 300 } catch { }
    try { if (-not $_.HasExited) { $_.Kill() } } catch { }
}
Start-Sleep -Milliseconds 300

# 2. Unregister COM & ASCOM Profiles
$exePath = Join-Path $InstallDir "ASCOM.TenMicronReset.Switch.exe"
if (Test-Path $exePath) {
    try {
        Start-Process -FilePath $exePath -ArgumentList "/unregserver /quiet" -Wait -NoNewWindow
    } catch { }
}

# 3. Remove shortcuts & Add/Remove Programs entry
if (Test-Path $DesktopLink)  { Remove-Item -Force -ErrorAction SilentlyContinue $DesktopLink }
if (Test-Path $StartMenuDir) { Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $StartMenuDir }
if (Test-Path $UninstallKey) { Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $UninstallKey }

# 4. Schedule cleanup of install folder after this script exits
if ((Test-Path $InstallDir) -and ($InstallDir -like "*AstroSense*")) {
    Start-Process -FilePath "cmd.exe" -ArgumentList "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q `"$InstallDir`"" -WindowStyle Hidden
}

if (-not $Silent) {
    [System.Windows.Forms.MessageBox]::Show(
        "AstroSense Box has been completely uninstalled and unregistered from ASCOM.",
        "Uninstall Complete",
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Information) | Out-Null
}
