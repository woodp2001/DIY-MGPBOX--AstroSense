<#
.SYNOPSIS
    Packages AstroSense Box (ASCOM Switch + Weather Drivers, Live Monitor GUI,
    Firmware, Wiring Diagram, User Manual & Graphical Installer Wizard) into a SINGLE
    standalone double-clickable Windows Installer EXE with embedded Option 1 icon and
    UAC requireAdministrator manifest. Zero third-party tools required!
#>
param(
    [string]$Version = "1.3.0"
)

$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) {
    throw "Could not find .NET Framework 4.x csc.exe."
}

$projectRoot = Split-Path $PSScriptRoot -Parent
$distDir     = Join-Path $projectRoot "dist"
$stageDir    = Join-Path $distDir "_stage"
$payloadRoot = Join-Path $stageDir "payload"
$iconPath    = Join-Path $projectRoot "ascom-driver\ASCOM.TenMicronReset.Switch\astrosense.ico"
$outExe      = Join-Path $distDir "AstroSense-Box-Installer-v$Version.exe"

if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
New-Item -ItemType Directory -Force -Path $payloadRoot | Out-Null

# 1. Stage all portable project files (zero personal paths!)
$copyPlan = @(
    @{ Src = "USER_MANUAL.md";                                                      Dst = "USER_MANUAL.md" },
    @{ Src = "AstroSense_Box_User_Manual.pdf";                                      Dst = "AstroSense_Box_User_Manual.pdf" },
    @{ Src = "nina-templates\AstroSense_10Micron_Startup.json";                     Dst = "nina-templates\AstroSense_10Micron_Startup.json" },
    @{ Src = "nina-templates\AstroSense_10Micron_Shutdown.json";                    Dst = "nina-templates\AstroSense_10Micron_Shutdown.json" },
    @{ Src = "nina-templates\AstroSense_10Micron_SmartStartup.json";                Dst = "nina-templates\AstroSense_10Micron_SmartStartup.json" },
    @{ Src = "nina-templates\AstroSense_10Micron_SmartShutdown.json";               Dst = "nina-templates\AstroSense_10Micron_SmartShutdown.json" },
    @{ Src = "nina-templates\AstroSense_10Micron_SoftReboot.json";                  Dst = "nina-templates\AstroSense_10Micron_SoftReboot.json" },
    @{ Src = "nina-templates\README.md";                                            Dst = "nina-templates\README.md" },
    @{ Src = "Install-AstroSense-Box.cmd";                                          Dst = "Install-AstroSense-Box.cmd" },
    @{ Src = "installer\Install-Wizard.ps1";                                        Dst = "installer\Install-Wizard.ps1" },
    @{ Src = "installer\Uninstall-AstroSense-Box.ps1";                              Dst = "installer\Uninstall-AstroSense-Box.ps1" },
    @{ Src = "hardware\pro_micro_wiring_diagram.jpg";                               Dst = "hardware\pro_micro_wiring_diagram.jpg" },
    @{ Src = "hardware\pro_micro_wiring_diagram.svg";                               Dst = "hardware\pro_micro_wiring_diagram.svg" },
    @{ Src = "firmware\TenMicronUsbReset\TenMicronUsbReset.ino";                    Dst = "firmware\TenMicronUsbReset\TenMicronUsbReset.ino" },
    @{ Src = "ascom-driver\Build-And-Register.ps1";                                 Dst = "ascom-driver\Build-And-Register.ps1" },
    @{ Src = "ascom-driver\tools\Test-TenMicronUsbReset.ps1";                       Dst = "ascom-driver\tools\Test-TenMicronUsbReset.ps1" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\astrosense.ico";             Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\astrosense.ico" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\AscomCompat.cs";             Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\AscomCompat.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\Program.cs";                 Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\Program.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\LocalServer.cs";             Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\LocalServer.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\ReferenceCountedObject.cs";  Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\ReferenceCountedObject.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\SharedHardware.cs";          Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\SharedHardware.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\TenMicronMountSync.cs";      Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\TenMicronMountSync.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\SwitchDriver.cs";            Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\SwitchDriver.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\ObservingConditionsDriver.cs"; Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\ObservingConditionsDriver.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\MonitorDashboardForm.cs";    Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\MonitorDashboardForm.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\SetupDialogForm.cs";         Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\SetupDialogForm.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\Properties\AssemblyInfo.cs"; Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\Properties\AssemblyInfo.cs" },
    @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\ASCOM.TenMicronReset.Switch.csproj"; Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\ASCOM.TenMicronReset.Switch.csproj" }
)

$prebuilt = Join-Path $projectRoot "ascom-driver\ASCOM.TenMicronReset.Switch\bin\Release\ASCOM.TenMicronReset.Switch.exe"
if (Test-Path $prebuilt) {
    $copyPlan += @{ Src = "ascom-driver\ASCOM.TenMicronReset.Switch\bin\Release\ASCOM.TenMicronReset.Switch.exe"; Dst = "ascom-driver\ASCOM.TenMicronReset.Switch\bin\Release\ASCOM.TenMicronReset.Switch.exe" }
}

foreach ($item in $copyPlan) {
    $s = Join-Path $projectRoot $item.Src
    $d = Join-Path $payloadRoot $item.Dst
    if (-not (Test-Path $s)) { throw "Missing required file for installer payload: $s" }
    New-Item -ItemType Directory -Force -Path (Split-Path $d -Parent) | Out-Null
    Copy-Item -Force $s $d
}

# 2. Compress staged payload into payload.zip
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath = Join-Path $stageDir "payload.zip"
[System.IO.Compression.ZipFile]::CreateFromDirectory($payloadRoot, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# 3. Generate UAC requireAdministrator manifest
$manifestPath = Join-Path $stageDir "installer.manifest"
$manifestXml = @"
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="$Version.0" name="AstroSenseBox.Installer"/>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v2">
    <security>
      <requestedPrivileges xmlns="urn:schemas-microsoft-com:asm.v3">
        <requestedExecutionLevel level="requireAdministrator" uiAccess="false" />
      </requestedPrivileges>
    </security>
  </trustInfo>
</assembly>
"@
[System.IO.File]::WriteAllText($manifestPath, $manifestXml, (New-Object System.Text.UTF8Encoding($false)))

# 4. Generate tiny C# self-extracting bootstrapper (.NET 4.x, zero console window)
$stubCsPath = Join-Path $stageDir "InstallerBootstrap.cs"
$stubCs = @"
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("AstroSense Box Installer")]
[assembly: AssemblyDescription("Standalone Windows Installer for AstroSense Box (10Micron GM1000HPS V2 ASCOM Switch + Weather + Live Monitor GUI)")]
[assembly: AssemblyCompany("Patrick Wood")]
[assembly: AssemblyProduct("AstroSense Box")]
[assembly: AssemblyVersion("$Version.0")]
[assembly: AssemblyFileVersion("$Version.0")]

internal static class InstallerBootstrap
{
    [STAThread]
    private static int Main(string[] args)
    {
        string workDir = Path.Combine(Path.GetTempPath(), "AstroSenseBox_Setup_" + Guid.NewGuid().ToString("N").Substring(0, 8));
        try
        {
            Directory.CreateDirectory(workDir);
            string zipFile = Path.Combine(workDir, "payload.zip");
            string extractDir = Path.Combine(workDir, "src");

            using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            {
                if (res == null)
                {
                    MessageBox.Show("Embedded installer payload is missing.", "AstroSense Box Installer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                using (FileStream fs = File.Create(zipFile))
                {
                    res.CopyTo(fs);
                }
            }

            ZipFile.ExtractToDirectory(zipFile, extractDir);
            string wizardPath = Path.Combine(extractDir, @"installer\Install-Wizard.ps1");

            string extraArgs = "";
            foreach (string a in args)
            {
                if (string.Equals(a, "/silent", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-silent", StringComparison.OrdinalIgnoreCase))
                {
                    extraArgs += " -Silent";
                }
            }

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + wizardPath + "\" -SourceRoot \"" + extractDir + "\"" + extraArgs,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (Process p = Process.Start(psi))
            {
                if (p != null)
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show("Installer failed to start:\n\n" + ex.Message, "AstroSense Box Installer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        finally
        {
            try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
        }
    }
}
"@
[System.IO.File]::WriteAllText($stubCsPath, $stubCs, (New-Object System.Text.UTF8Encoding($false)))

if (Test-Path $outExe) { Remove-Item -Force $outExe }

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/warn:4",
    "/warnaserror",
    "/win32manifest:$manifestPath",
    "/resource:$zipPath,payload.zip",
    "/out:$outExe",
    "/r:System.dll",
    "/r:System.IO.Compression.FileSystem.dll",
    "/r:System.Windows.Forms.dll",
    $stubCsPath
)
if (Test-Path $iconPath) {
    $cscArgs += "/win32icon:$iconPath"
}

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Failed to compile standalone installer EXE (exit $LASTEXITCODE)."
}

Remove-Item -Recurse -Force $stageDir
$sizeKb = [Math]::Round((Get-Item $outExe).Length / 1KB, 1)
Write-Host "Built standalone Windows Installer EXE: $outExe ($sizeKb KB)" -ForegroundColor Green

# 5. Also build zero-install Portable Windows Dashboard EXE (runs on ANY Windows 10/11 PC, zero UAC, zero ASCOM required!)
$portableExe = Join-Path $distDir "AstroSense-Box-Monitor-Portable-v$Version.exe"
if (Test-Path $portableExe) { Remove-Item -Force $portableExe }
$srcDir = Join-Path $projectRoot "ascom-driver\ASCOM.TenMicronReset.Switch"
$portableSources = @(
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
$portableArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu32bitpreferred",
    "/warn:4",
    "/warnaserror",
    "/define:STANDALONE_NO_ASCOM",
    "/out:$portableExe",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll"
)
if (Test-Path $iconPath) { $portableArgs += "/win32icon:$iconPath" }
& $csc @portableArgs @portableSources
if ($LASTEXITCODE -ne 0) {
    throw "Failed to compile Portable Windows Monitor EXE (exit $LASTEXITCODE)."
}
$pSizeKb = [Math]::Round((Get-Item $portableExe).Length / 1KB, 1)
Write-Host "Built zero-install Portable Windows EXE: $portableExe ($pSizeKb KB)" -ForegroundColor Green
