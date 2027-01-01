<#
.SYNOPSIS
    Graphical Windows Installer Wizard for AstroSense Box (10Micron GM1000HPS V2 — Rev 1.2).
    PC-agnostic: auto-detects ASCOM Platform 7.x or 6.6, compiles cleanly with Windows'
    built-in .NET 4.x compiler (no Visual Studio needed), embeds astrosense.ico, installs
    to Program Files, registers both ASCOM Switch & Weather drivers, creates shortcuts,
    and registers Windows Add/Remove Programs uninstallation.
#>
param(
    [string]$SourceRoot = "",
    [switch]$Silent,
    [string]$InstallDir = "$env:ProgramFiles\AstroSense Box"
)

$ErrorActionPreference = "Stop"

# Resolve project source root (works from installer\ subfolder OR extracted temp dir)
if ([string]::IsNullOrWhiteSpace($SourceRoot)) {
    if (Test-Path (Join-Path $PSScriptRoot "ascom-driver\ASCOM.TenMicronReset.Switch\Program.cs")) {
        $SourceRoot = $PSScriptRoot
    } elseif (Test-Path (Join-Path (Split-Path $PSScriptRoot -Parent) "ascom-driver\ASCOM.TenMicronReset.Switch\Program.cs")) {
        $SourceRoot = Split-Path $PSScriptRoot -Parent
    } else {
        $SourceRoot = $PSScriptRoot
    }
}

$AppName        = "AstroSense Box (10Micron GM1000HPS V2)"
$AppVersion     = "1.3.0"
$AppPublisher   = "Patrick Wood"
$UninstallKey   = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\AstroSenseBox"
$StartMenuDir   = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\AstroSense Box"
$DesktopLink    = Join-Path ([Environment]::GetFolderPath("CommonDesktopDirectory")) "AstroSense Box.lnk"

function Test-IsAdmin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $p  = New-Object Security.Principal.WindowsPrincipal($id)
    return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Auto-elevate via UAC if not running as Administrator
if (-not (Test-IsAdmin)) {
    $argList = @(
        "-NoProfile",
        "-ExecutionPolicy", "Bypass",
        "-WindowStyle", "Hidden",
        "-File", "`"$PSCommandPath`"",
        "-SourceRoot", "`"$SourceRoot`"",
        "-InstallDir", "`"$InstallDir`""
    )
    if ($Silent) { $argList += "-Silent" }
    Start-Process -FilePath "powershell.exe" -ArgumentList $argList -Verb RunAs
    exit 0
}

function Find-AscomEnvironment {
    $roots = @(
        "C:\Program Files (x86)\Common Files\ASCOM\Interface",
        "C:\Program Files\Common Files\ASCOM\Interface",
        "C:\Program Files (x86)\ASCOM\Platform 7 Developer Components\Components\Platform7",
        "C:\Program Files (x86)\ASCOM\Platform 6 Developer Components\Components\Platform6"
    )
    foreach ($dir in $roots) {
        $devDll  = Join-Path $dir "ASCOM.DeviceInterfaces.dll"
        $utilDll = Join-Path $dir "ASCOM.Utilities.dll"
        $excDll  = Join-Path $dir "ASCOM.Exceptions.dll"
        if ((Test-Path $devDll) -and (Test-Path $utilDll) -and (Test-Path $excDll)) {
            $isPlatform7 = $false
            try {
                $bytes = [System.IO.File]::ReadAllBytes($devDll)
                $asm = [System.Reflection.Assembly]::Load($bytes)
                if ($null -ne $asm.GetType("ASCOM.DeviceInterface.ISwitchV3")) {
                    $isPlatform7 = $true
                }
            } catch {
                # Fallback heuristic by directory name
                if ($dir -like "*Platform 7*") { $isPlatform7 = $true }
            }
            return @{
                Found       = $true
                Dir         = $dir
                IsPlatform7 = $isPlatform7
                Label       = if ($isPlatform7) { "ASCOM Platform 7.x (ISwitchV3 + IObservingConditionsV2)" } else { "ASCOM Platform 6.x (ISwitchV2 + IObservingConditions)" }
            }
        }
    }
    return @{
        Found       = $false
        Dir         = ""
        IsPlatform7 = $false
        Label       = "Not Installed — Standalone Windows Mode (Dashboard + USB + 10Micron TCP:3490 Sync)"
    }
}

function New-ShortcutFile {
    param(
        [string]$ShortcutPath,
        [string]$TargetPath,
        [string]$Arguments = "",
        [string]$WorkingDirectory = "",
        [string]$Description = "",
        [string]$IconLocation = ""
    )
    $parent = Split-Path $ShortcutPath -Parent
    if (-not (Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
    $shell = New-Object -ComObject WScript.Shell
    $lnk = $shell.CreateShortcut($ShortcutPath)
    $lnk.TargetPath = $TargetPath
    if ($Arguments)        { $lnk.Arguments = $Arguments }
    if ($WorkingDirectory) { $lnk.WorkingDirectory = $WorkingDirectory }
    if ($Description)      { $lnk.Description = $Description }
    if ($IconLocation)     { $lnk.IconLocation = $IconLocation }
    $lnk.Save()
}

function Invoke-Installation {
    param(
        [string]$TargetDir,
        [bool]$DoRegisterAscom,
        [bool]$DoDesktopShortcut,
        [bool]$DoStartMenu,
        [bool]$DoExtras,
        [scriptblock]$LogCallback,
        [scriptblock]$ProgressCallback
    )

    & $ProgressCallback 5
    & $LogCallback "Checking environment..."

    $ascom = Find-AscomEnvironment
    if ($ascom.Found) {
        & $LogCallback ("Detected: " + $ascom.Label)
        & $LogCallback ("ASCOM Assemblies: " + $ascom.Dir)
    } else {
        & $LogCallback "ASCOM Platform not detected — installing in Standalone Windows Mode (zero dependencies)."
        & $LogCallback "Tip: Install ASCOM Platform 7/6 anytime and re-run this installer to add N.I.N.A. drivers."
        $DoRegisterAscom = $false
    }

    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) {
        $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    }
    if (-not (Test-Path $csc)) {
        throw ".NET Framework 4.x compiler (csc.exe) was not found."
    }

    & $ProgressCallback 15
    & $LogCallback "Stopping any running AstroSense Box Local Server instances..."
    Get-Process -Name "ASCOM.TenMicronReset.Switch" -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 300 } catch { }
        try { if (-not $_.HasExited) { $_.Kill() } } catch { }
    }
    Start-Sleep -Milliseconds 300

    & $ProgressCallback 25
    if (-not (Test-Path $TargetDir)) {
        New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null
    }
    & $LogCallback ("Install directory ready: " + $TargetDir)

    $outExe      = Join-Path $TargetDir "ASCOM.TenMicronReset.Switch.exe"
    $srcDir      = Join-Path $SourceRoot "ascom-driver\ASCOM.TenMicronReset.Switch"
    $iconSrc     = Join-Path $srcDir "astrosense.ico"
    $iconDst     = Join-Path $TargetDir "astrosense.ico"
    $prebuiltExe = Join-Path $srcDir "bin\Release\ASCOM.TenMicronReset.Switch.exe"

    if (Test-Path $iconSrc) { Copy-Item -Force $iconSrc $iconDst }

    if (Test-Path (Join-Path $srcDir "Program.cs")) {
        & $ProgressCallback 40
        & $LogCallback "Compiling AstroSense Box ASCOM Local Server & Live Monitor GUI..."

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

        $cscArgs = @(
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
        if ($ascom.Found) {
            $cscArgs += ("/r:" + (Join-Path $ascom.Dir "ASCOM.DeviceInterfaces.dll"))
            $cscArgs += ("/r:" + (Join-Path $ascom.Dir "ASCOM.Exceptions.dll"))
            $cscArgs += ("/r:" + (Join-Path $ascom.Dir "ASCOM.Utilities.dll"))
            if ($ascom.IsPlatform7) { $cscArgs += "/define:ASCOM_PLATFORM_7" }
        } else {
            $cscArgs += "/define:STANDALONE_NO_ASCOM"
        }
        if (Test-Path $iconSrc) { $cscArgs += "/win32icon:$iconSrc" }

        $compileOut = & $csc @cscArgs @sources 2>&1
        if ($LASTEXITCODE -ne 0) {
            throw ("Compilation failed (exit " + $LASTEXITCODE + "):`n" + ($compileOut -join "`n"))
        }
        & $LogCallback "Compiled AstroSense Box cleanly (0 errors, icon embedded)."
    } elseif (Test-Path $prebuiltExe) {
        & $ProgressCallback 45
        Copy-Item -Force $prebuiltExe $outExe
        & $LogCallback "Copied pre-built ASCOM.TenMicronReset.Switch.exe."
    } else {
        throw "Could not find driver source files or pre-built binary in: $SourceRoot"
    }

    & $ProgressCallback 60
    & $LogCallback "Copying uninstaller, documentation, wiring diagram, and tools..."

    # Copy Uninstaller script
    $uninstSrc = Join-Path $SourceRoot "installer\Uninstall-AstroSense-Box.ps1"
    if (-not (Test-Path $uninstSrc)) { $uninstSrc = Join-Path $PSScriptRoot "Uninstall-AstroSense-Box.ps1" }
    $uninstDst = Join-Path $TargetDir "Uninstall-AstroSense-Box.ps1"
    if (Test-Path $uninstSrc) { Copy-Item -Force $uninstSrc $uninstDst }

    # Copy User Manual (PDF + Markdown), N.I.N.A. Templates & Wiring Diagram
    $pdfSrc = Join-Path $SourceRoot "AstroSense_Box_User_Manual.pdf"
    if (Test-Path $pdfSrc) { Copy-Item -Force $pdfSrc (Join-Path $TargetDir "AstroSense_Box_User_Manual.pdf") }

    $manualSrc = Join-Path $SourceRoot "USER_MANUAL.md"
    if (Test-Path $manualSrc) { Copy-Item -Force $manualSrc (Join-Path $TargetDir "USER_MANUAL.md") }

    $ninaSrcDir = Join-Path $SourceRoot "nina-templates"
    if (Test-Path $ninaSrcDir) {
        $ninaDst = Join-Path $TargetDir "nina-templates"
        New-Item -ItemType Directory -Force -Path $ninaDst | Out-Null
        Get-ChildItem -File $ninaSrcDir | ForEach-Object { Copy-Item -Force $_.FullName (Join-Path $ninaDst $_.Name) }
    }

    $wiringJpg = Join-Path $SourceRoot "hardware\pro_micro_wiring_diagram.jpg"
    $wiringSvg = Join-Path $SourceRoot "hardware\pro_micro_wiring_diagram.svg"
    if ((Test-Path $wiringJpg) -or (Test-Path $wiringSvg)) {
        $hwDst = Join-Path $TargetDir "hardware"
        New-Item -ItemType Directory -Force -Path $hwDst | Out-Null
        if (Test-Path $wiringJpg) { Copy-Item -Force $wiringJpg (Join-Path $hwDst "pro_micro_wiring_diagram.jpg") }
        if (Test-Path $wiringSvg) { Copy-Item -Force $wiringSvg (Join-Path $hwDst "pro_micro_wiring_diagram.svg") }
    }

    if ($DoExtras) {
        $fwSrc = Join-Path $SourceRoot "firmware\TenMicronUsbReset\TenMicronUsbReset.ino"
        if (Test-Path $fwSrc) {
            $fwDst = Join-Path $TargetDir "firmware\TenMicronUsbReset"
            New-Item -ItemType Directory -Force -Path $fwDst | Out-Null
            Copy-Item -Force $fwSrc (Join-Path $fwDst "TenMicronUsbReset.ino")
        }
        $cliSrc = Join-Path $SourceRoot "ascom-driver\tools\Test-TenMicronUsbReset.ps1"
        if (Test-Path $cliSrc) {
            $toolsDst = Join-Path $TargetDir "tools"
            New-Item -ItemType Directory -Force -Path $toolsDst | Out-Null
            Copy-Item -Force $cliSrc (Join-Path $toolsDst "Test-TenMicronUsbReset.ps1")
        }
    }

    if ($DoRegisterAscom) {
        & $ProgressCallback 78
        & $LogCallback "Registering COM Local Server (ASCOM Switch + ObservingConditions)..."
        $regProc = Start-Process -FilePath $outExe -ArgumentList "/regserver /quiet" -Wait -PassThru -NoNewWindow
        if ($regProc.ExitCode -ne 0) {
            throw ("COM / ASCOM registration failed with exit code " + $regProc.ExitCode)
        }
        & $LogCallback "Registered ASCOM.TenMicronReset.Switch & ASCOM.TenMicronReset.ObservingConditions."
    }

    & $ProgressCallback 88
    $lnkIcon = if (Test-Path $iconDst) { $iconDst } else { "$outExe,0" }
    if ($DoDesktopShortcut) {
        New-ShortcutFile -ShortcutPath $DesktopLink -TargetPath $outExe -WorkingDirectory $TargetDir -Description "Launch AstroSense Box Live Monitor & Reboot Dashboard" -IconLocation $lnkIcon
        & $LogCallback "Created Desktop shortcut."
    }

    if ($DoStartMenu) {
        New-ShortcutFile -ShortcutPath (Join-Path $StartMenuDir "AstroSense Box Monitor.lnk") -TargetPath $outExe -WorkingDirectory $TargetDir -Description "Live Weather, GPS & Mount Reboot Dashboard" -IconLocation $lnkIcon
        New-ShortcutFile -ShortcutPath (Join-Path $StartMenuDir "ASCOM Settings Dialog.lnk") -TargetPath $outExe -Arguments "/setup" -WorkingDirectory $TargetDir -Description "Configure COM Port, Relay Timings & 10Micron Ethernet IP" -IconLocation $lnkIcon
        $pdfPath = Join-Path $TargetDir "AstroSense_Box_User_Manual.pdf"
        $manPath = Join-Path $TargetDir "USER_MANUAL.md"
        if (Test-Path $pdfPath) {
            New-ShortcutFile -ShortcutPath (Join-Path $StartMenuDir "User Manual (PDF).lnk") -TargetPath $pdfPath -WorkingDirectory $TargetDir -Description "Open AstroSense Box Printable User Manual (PDF)"
        } elseif (Test-Path $manPath) {
            New-ShortcutFile -ShortcutPath (Join-Path $StartMenuDir "User Manual.lnk") -TargetPath $manPath -WorkingDirectory $TargetDir -Description "Open AstroSense Box User Manual"
        }
        $ninaFolder = Join-Path $TargetDir "nina-templates"
        if (Test-Path $ninaFolder) {
            New-ShortcutFile -ShortcutPath (Join-Path $StartMenuDir "N.I.N.A. Sequencer Templates.lnk") -TargetPath $ninaFolder -WorkingDirectory $ninaFolder -Description "Open Ready-to-Import N.I.N.A. 3.x Sequencer Templates"
        }
        $diagPath = Join-Path $TargetDir "hardware\pro_micro_wiring_diagram.jpg"
        if (Test-Path $diagPath) {
            New-ShortcutFile -ShortcutPath (Join-Path $StartMenuDir "Wiring Diagram.lnk") -TargetPath $diagPath -WorkingDirectory $TargetDir -Description "View Wiring Diagram (Rev 1.2.1)"
        }
        if (Test-Path $uninstDst) {
            New-ShortcutFile -ShortcutPath (Join-Path $StartMenuDir "Uninstall AstroSense Box.lnk") -TargetPath "powershell.exe" -Arguments "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$uninstDst`"" -WorkingDirectory $TargetDir -Description "Uninstall AstroSense Box"
        }
        & $LogCallback "Created Start Menu shortcuts."
    }

    & $ProgressCallback 95
    & $LogCallback "Registering Windows Add/Remove Programs uninstaller..."
    New-Item -Path $UninstallKey -Force | Out-Null
    Set-ItemProperty -Path $UninstallKey -Name "DisplayName"      -Value $AppName
    Set-ItemProperty -Path $UninstallKey -Name "DisplayVersion"   -Value $AppVersion
    Set-ItemProperty -Path $UninstallKey -Name "Publisher"        -Value $AppPublisher
    Set-ItemProperty -Path $UninstallKey -Name "InstallLocation"  -Value $TargetDir
    Set-ItemProperty -Path $UninstallKey -Name "DisplayIcon"      -Value $lnkIcon
    Set-ItemProperty -Path $UninstallKey -Name "UninstallString"  -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$uninstDst`""
    Set-ItemProperty -Path $UninstallKey -Name "NoModify"         -Value 1 -Type DWord
    Set-ItemProperty -Path $UninstallKey -Name "NoRepair"         -Value 1 -Type DWord
    Set-ItemProperty -Path $UninstallKey -Name "EstimatedSize"    -Value 2048 -Type DWord

    & $ProgressCallback 100
    & $LogCallback "AstroSense Box installation complete! Ready for N.I.N.A. or Live Monitor GUI."
    return $outExe
}

if ($Silent) {
    Invoke-Installation -TargetDir $InstallDir -DoRegisterAscom $true -DoDesktopShortcut $true -DoStartMenu $true -DoExtras $true -LogCallback { param($m) Write-Host $m } -ProgressCallback { param($p) }
    exit 0
}

# =============================================================================
# GRAPHICAL DARK-MODE INSTALLER WIZARD (WinForms)
# =============================================================================
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$bgCanvas   = [System.Drawing.Color]::FromArgb(15, 23, 42)
$bgCard     = [System.Drawing.Color]::FromArgb(30, 41, 59)
$borderClr  = [System.Drawing.Color]::FromArgb(51, 65, 85)
$txtPrimary = [System.Drawing.Color]::FromArgb(248, 250, 252)
$txtMuted   = [System.Drawing.Color]::FromArgb(148, 163, 184)
$accCyan    = [System.Drawing.Color]::FromArgb(56, 189, 248)
$accGreen   = [System.Drawing.Color]::FromArgb(74, 222, 128)
$accAmber   = [System.Drawing.Color]::FromArgb(250, 204, 21)
$accRed     = [System.Drawing.Color]::FromArgb(248, 113, 113)

$form = New-Object System.Windows.Forms.Form
$form.Text = "AstroSense Box — Setup Wizard (v$AppVersion)"
$form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::None
$form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::FixedDialog
$form.MaximizeBox = $false
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
$form.ClientSize = New-Object System.Drawing.Size(600, 504)
$form.BackColor = $bgCanvas
$form.ForeColor = $txtPrimary
$form.Font = New-Object System.Drawing.Font("Segoe UI", 9.0)
$wizardIco = Join-Path $SourceRoot "ascom-driver\ASCOM.TenMicronReset.Switch\astrosense.ico"
if (Test-Path $wizardIco) {
    try { $form.Icon = New-Object System.Drawing.Icon($wizardIco) } catch { }
}

function New-Card([int]$x, [int]$y, [int]$w, [int]$h) {
    $p = New-Object System.Windows.Forms.Panel
    $p.Location = New-Object System.Drawing.Point($x, $y)
    $p.Size = New-Object System.Drawing.Size($w, $h)
    $p.BackColor = $bgCard
    $p.Add_Paint({
        param($s, $e)
        $pen = New-Object System.Drawing.Pen($borderClr, 1)
        $e.Graphics.DrawRectangle($pen, 0, 0, $s.Width - 1, $s.Height - 1)
        $pen.Dispose()
    })
    return $p
}

# Header Banner
$pnlTop = New-Card 14 14 572 74
$form.Controls.Add($pnlTop)

$barTop = New-Object System.Windows.Forms.Panel
$barTop.Location = New-Object System.Drawing.Point(1, 1)
$barTop.Size = New-Object System.Drawing.Size(570, 4)
$barTop.BackColor = $accCyan
$pnlTop.Controls.Add($barTop)

$lblTitle = New-Object System.Windows.Forms.Label
$lblTitle.Text = "ASTROSENSE BOX — 10MICRON INSTALLER"
$lblTitle.Font = New-Object System.Drawing.Font("Segoe UI", 11.5, [System.Drawing.FontStyle]::Bold)
$lblTitle.ForeColor = $txtPrimary
$lblTitle.Location = New-Object System.Drawing.Point(14, 14)
$lblTitle.Size = New-Object System.Drawing.Size(540, 24)
$pnlTop.Controls.Add($lblTitle)

$lblSub = New-Object System.Windows.Forms.Label
$lblSub.Text = "ASCOM Switch && Weather Drivers, Live Monitor GUI, Direct TCP:3490 Sync && Firmware Tools"
$lblSub.ForeColor = $txtMuted
$lblSub.Font = New-Object System.Drawing.Font("Segoe UI", 8.5)
$lblSub.Location = New-Object System.Drawing.Point(14, 42)
$lblSub.Size = New-Object System.Drawing.Size(544, 20)
$pnlTop.Controls.Add($lblSub)

# Environment Detection Card
$ascomEnv = Find-AscomEnvironment
$pnlEnv = New-Card 14 98 572 56
$form.Controls.Add($pnlEnv)

$lblAscomCap = New-Object System.Windows.Forms.Label
$lblAscomCap.Text = "DETECTED ASCOM PLATFORM"
$lblAscomCap.Font = New-Object System.Drawing.Font("Consolas", 8.5, [System.Drawing.FontStyle]::Bold)
$lblAscomCap.ForeColor = $txtMuted
$lblAscomCap.Location = New-Object System.Drawing.Point(14, 8)
$lblAscomCap.Size = New-Object System.Drawing.Size(300, 16)
$pnlEnv.Controls.Add($lblAscomCap)

$lblAscomVal = New-Object System.Windows.Forms.Label
$lblAscomVal.Text = $ascomEnv.Label
$lblAscomVal.Font = New-Object System.Drawing.Font("Segoe UI", 9.5, [System.Drawing.FontStyle]::Bold)
$lblAscomVal.ForeColor = if ($ascomEnv.Found) { $accGreen } else { $accAmber }
$lblAscomVal.Location = New-Object System.Drawing.Point(14, 26)
$lblAscomVal.Size = New-Object System.Drawing.Size(544, 22)
$pnlEnv.Controls.Add($lblAscomVal)

# Install Options Card
$pnlOpt = New-Card 14 164 572 152
$form.Controls.Add($pnlOpt)

$lblDir = New-Object System.Windows.Forms.Label
$lblDir.Text = "Install Folder:"
$lblDir.ForeColor = $txtMuted
$lblDir.Location = New-Object System.Drawing.Point(14, 15)
$lblDir.Size = New-Object System.Drawing.Size(92, 20)
$pnlOpt.Controls.Add($lblDir)

$txtDir = New-Object System.Windows.Forms.TextBox
$txtDir.Text = $InstallDir
$txtDir.Location = New-Object System.Drawing.Point(108, 12)
$txtDir.Size = New-Object System.Drawing.Size(366, 24)
$txtDir.BackColor = $bgCanvas
$txtDir.ForeColor = $txtPrimary
$txtDir.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
$pnlOpt.Controls.Add($txtDir)

$btnBrowse = New-Object System.Windows.Forms.Button
$btnBrowse.Text = "Browse..."
$btnBrowse.Location = New-Object System.Drawing.Point(482, 11)
$btnBrowse.Size = New-Object System.Drawing.Size(76, 25)
$btnBrowse.BackColor = [System.Drawing.Color]::FromArgb(51, 65, 85)
$btnBrowse.ForeColor = $txtPrimary
$btnBrowse.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnBrowse.Add_Click({
    $fbd = New-Object System.Windows.Forms.FolderBrowserDialog
    $fbd.SelectedPath = $txtDir.Text
    if ($fbd.ShowDialog($form) -eq [System.Windows.Forms.DialogResult]::OK) {
        $txtDir.Text = $fbd.SelectedPath
    }
    $fbd.Dispose()
})
$pnlOpt.Controls.Add($btnBrowse)

$chkReg = New-Object System.Windows.Forms.CheckBox
$chkReg.Text = if ($ascomEnv.Found) { "Register ASCOM Drivers (Switch && ObservingConditions Weather) for N.I.N.A." } else { "Register ASCOM Drivers (skipped — install ASCOM Platform later & re-run to enable)" }
$chkReg.Checked = $ascomEnv.Found
$chkReg.Enabled = $ascomEnv.Found
$chkReg.ForeColor = if ($ascomEnv.Found) { $txtPrimary } else { $txtMuted }
$chkReg.Location = New-Object System.Drawing.Point(16, 48)
$chkReg.Size = New-Object System.Drawing.Size(540, 22)
$pnlOpt.Controls.Add($chkReg)

$chkDesk = New-Object System.Windows.Forms.CheckBox
$chkDesk.Text = "Create Desktop Shortcut (AstroSense Box)"
$chkDesk.Checked = $true
$chkDesk.ForeColor = $txtPrimary
$chkDesk.Location = New-Object System.Drawing.Point(16, 74)
$chkDesk.Size = New-Object System.Drawing.Size(540, 22)
$pnlOpt.Controls.Add($chkDesk)

$chkStart = New-Object System.Windows.Forms.CheckBox
$chkStart.Text = "Create Start Menu Shortcuts (Monitor GUI, ASCOM Setup, Manual, Wiring Diagram)"
$chkStart.Checked = $true
$chkStart.ForeColor = $txtPrimary
$chkStart.Location = New-Object System.Drawing.Point(16, 100)
$chkStart.Size = New-Object System.Drawing.Size(540, 22)
$pnlOpt.Controls.Add($chkStart)

$chkExtras = New-Object System.Windows.Forms.CheckBox
$chkExtras.Text = "Include Arduino Firmware (.ino) && PowerShell CLI Test Utility in Install Folder"
$chkExtras.Checked = $true
$chkExtras.ForeColor = $txtPrimary
$chkExtras.Location = New-Object System.Drawing.Point(16, 124)
$chkExtras.Size = New-Object System.Drawing.Size(540, 22)
$pnlOpt.Controls.Add($chkExtras)

# Progress & Log Card
$pnlLog = New-Card 14 326 572 118
$form.Controls.Add($pnlLog)

$prg = New-Object System.Windows.Forms.ProgressBar
$prg.Location = New-Object System.Drawing.Point(14, 12)
$prg.Size = New-Object System.Drawing.Size(544, 12)
$prg.Minimum = 0
$prg.Maximum = 100
$pnlLog.Controls.Add($prg)

$txtLog = New-Object System.Windows.Forms.TextBox
$txtLog.Multiline = $true
$txtLog.ReadOnly = $true
$txtLog.ScrollBars = [System.Windows.Forms.ScrollBars]::Vertical
$txtLog.BackColor = $bgCanvas
$txtLog.ForeColor = $accCyan
$txtLog.Font = New-Object System.Drawing.Font("Consolas", 8.5)
$txtLog.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
$txtLog.Location = New-Object System.Drawing.Point(14, 32)
$txtLog.Size = New-Object System.Drawing.Size(544, 74)
$txtLog.Text = "Ready to install AstroSense Box v$AppVersion.`r`nClick Install to compile, register ASCOM drivers, and install shortcuts."
$pnlLog.Controls.Add($txtLog)

# Bottom Action Buttons
$chkLaunch = New-Object System.Windows.Forms.CheckBox
$chkLaunch.Text = "Launch Live Monitor Dashboard when finished"
$chkLaunch.Checked = $true
$chkLaunch.ForeColor = $txtPrimary
$chkLaunch.Location = New-Object System.Drawing.Point(16, 462)
$chkLaunch.Size = New-Object System.Drawing.Size(310, 22)
$form.Controls.Add($chkLaunch)

$btnInstall = New-Object System.Windows.Forms.Button
$btnInstall.Text = "Install"
$btnInstall.Location = New-Object System.Drawing.Point(362, 456)
$btnInstall.Size = New-Object System.Drawing.Size(124, 34)
$btnInstall.BackColor = [System.Drawing.Color]::FromArgb(2, 132, 199)
$btnInstall.ForeColor = [System.Drawing.Color]::White
$btnInstall.Font = New-Object System.Drawing.Font("Segoe UI", 9.5, [System.Drawing.FontStyle]::Bold)
$btnInstall.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnInstall.Enabled = $true
$form.Controls.Add($btnInstall)

$btnClose = New-Object System.Windows.Forms.Button
$btnClose.Text = "Cancel"
$btnClose.Location = New-Object System.Drawing.Point(494, 456)
$btnClose.Size = New-Object System.Drawing.Size(92, 34)
$btnClose.BackColor = [System.Drawing.Color]::FromArgb(51, 65, 85)
$btnClose.ForeColor = $txtPrimary
$btnClose.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnClose.Add_Click({ $form.Close() })
$form.Controls.Add($btnClose)

$script:installedExePath = ""

$btnInstall.Add_Click({
    if ($btnInstall.Text -eq "Finish") {
        if ($chkLaunch.Checked -and $script:installedExePath -and (Test-Path $script:installedExePath)) {
            # Launch via explorer.exe so the Dashboard starts at normal user privilege (not elevated Admin),
            # allowing non-elevated ASCOM clients (N.I.N.A. / ASCOM Diagnostics) to share this Local Server cleanly.
            Start-Process -FilePath "explorer.exe" -ArgumentList "`"$script:installedExePath`""
        }
        $form.Close()
        return
    }

    $btnInstall.Enabled = $false
    $btnClose.Enabled = $false
    $txtDir.Enabled = $false
    $btnBrowse.Enabled = $false
    $txtLog.Clear()

    $logCb = {
        param($line)
        $txtLog.AppendText($line + "`r`n")
        $txtLog.SelectionStart = $txtLog.TextLength
        $txtLog.ScrollToCaret()
        [System.Windows.Forms.Application]::DoEvents()
    }
    $prgCb = {
        param($val)
        $prg.Value = [Math]::Max(0, [Math]::Min(100, [int]$val))
        [System.Windows.Forms.Application]::DoEvents()
    }

    try {
        $script:installedExePath = Invoke-Installation `
            -TargetDir $txtDir.Text.Trim() `
            -DoRegisterAscom $chkReg.Checked `
            -DoDesktopShortcut $chkDesk.Checked `
            -DoStartMenu $chkStart.Checked `
            -DoExtras $chkExtras.Checked `
            -LogCallback $logCb `
            -ProgressCallback $prgCb

        $txtLog.ForeColor = $accGreen
        $btnInstall.Text = "Finish"
        $btnInstall.BackColor = [System.Drawing.Color]::FromArgb(21, 128, 61)
        $btnInstall.Enabled = $true
        $btnClose.Text = "Close"
        $btnClose.Enabled = $true
    } catch {
        $txtLog.ForeColor = $accRed
        & $logCb ("ERROR: " + $_.Exception.Message)
        [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Installation Failed", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
        $btnInstall.Enabled = $true
        $btnClose.Enabled = $true
        $txtDir.Enabled = $true
        $btnBrowse.Enabled = $true
    }
})

[void]$form.ShowDialog()
