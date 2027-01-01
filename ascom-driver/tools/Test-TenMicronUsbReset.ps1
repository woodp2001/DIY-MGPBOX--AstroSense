<#
.SYNOPSIS
    Bench diagnostic & control utility for the 10Micron GM1000HPS V2 USB Reset Controller.

.EXAMPLE
    .\Test-TenMicronUsbReset.ps1 -Action Status
    .\Test-TenMicronUsbReset.ps1 -Port COM5 -Action Pulse
    .\Test-TenMicronUsbReset.ps1 -Action SoftReboot
    .\Test-TenMicronUsbReset.ps1 -Action Abort
#>
param(
    [string]$Port = "",
    [ValidateSet("Status", "Weather", "Gps", "All", "SyncWeather", "SyncGps", "Pulse", "SoftReboot", "Abort", "Config")]
    [string]$Action = "All",
    [string]$MountIp = "",
    [int]$MountPort = 3490,
    [int]$PulseMs = 1500,
    [int]$SoftWaitMs = 35000
)

$ErrorActionPreference = "Stop"

function New-ControllerPort([string]$PortName, [bool]$DtrEnable = $false) {
    $sp = New-Object System.IO.Ports.SerialPort $PortName, 115200, ([System.IO.Ports.Parity]::None), 8, ([System.IO.Ports.StopBits]::One)
    $sp.Handshake = [System.IO.Ports.Handshake]::None
    $sp.DtrEnable = $DtrEnable  # false = Nano/Uno (no reset); true = Micro/Pro Micro (ATmega32U4 CDC)
    $sp.RtsEnable = $false
    $sp.NewLine = "`n"
    $sp.ReadTimeout = 800
    $sp.WriteTimeout = 1000
    return $sp
}

function Open-VerifiedPort([string]$PortName) {
    foreach ($dtr in @($false, $true)) {
        $sp = $null
        try {
            $sp = New-ControllerPort $PortName $dtr
            $sp.Open()
            Start-Sleep -Milliseconds 100
            for ($try = 0; $try -lt 4; $try++) {
                try {
                    $sp.DiscardInBuffer()
                    $sp.WriteLine("ID?")
                    $resp = $sp.ReadLine().Trim()
                    if ($resp -like "OK:10M-USB-RST,*") {
                        $sp.ReadTimeout = 1500
                        return @{ Port = $sp; Id = $resp; Dtr = $dtr }
                    }
                } catch {
                    Start-Sleep -Milliseconds 250
                }
            }
            $sp.Close(); $sp.Dispose()
        } catch {
            if ($sp) { try { $sp.Dispose() } catch {} }
        }
    }
    return $null
}

function Find-ControllerPort {
    foreach ($p in [System.IO.Ports.SerialPort]::GetPortNames()) {
        $res = Open-VerifiedPort $p
        if ($res) {
            Write-Host "Auto-detected 10Micron USB Reset Controller on $p ($($res.Id), DTR=$($res.Dtr))" -ForegroundColor Green
            $res.Port.Close(); $res.Port.Dispose()
            return $p
        }
    }
    throw "No 10M-USB-RST controller detected on any COM port."
}

if ([string]::IsNullOrWhiteSpace($Port)) {
    $Port = Find-ControllerPort
}

function Send-MountTcpBatch([string]$HostIp, [int]$TcpPort, [array]$Commands) {
    $tcp = New-Object System.Net.Sockets.TcpClient
    $results = @()
    try {
        if (-not $tcp.ConnectAsync($HostIp, $TcpPort).Wait(2000)) { throw "Timeout connecting to 10Micron at ${HostIp}:${TcpPort}" }
        $ns = $tcp.GetStream()
        $ns.ReadTimeout = 2000; $ns.WriteTimeout = 2000
        foreach ($item in $Commands) {
            $bytes = [System.Text.Encoding]::ASCII.GetBytes($item.Cmd)
            $ns.Write($bytes, 0, $bytes.Length); $ns.Flush()
            if ($item.Mode -eq 'None') {
                $results += ""
            } elseif ($item.Mode -eq 'Hash') {
                $sb = New-Object System.Text.StringBuilder
                while ($sb.Length -lt 64) {
                    $b = $ns.ReadByte(); if ($b -lt 0) { break }
                    if ([char]$b -eq '#') { break }
                    [void]$sb.Append([char]$b)
                }
                $results += $sb.ToString()
            } else {
                $b = $ns.ReadByte()
                if ($b -ge 0) { $results += [string][char]$b } else { $results += "" }
            }
        }
        return ,$results
    } finally { $tcp.Close() }
}

$cmd = switch ($Action) {
    "Status"      { "STAT?" }
    "Weather"     { "ENV?" }
    "Gps"         { "GPS?" }
    "All"         { "ALL" }
    "SyncWeather" { "SYNCW" }
    "SyncGps"     { "SYNCG" }
    "Pulse"       { "PULSE $PulseMs" }
    "SoftReboot"  { "SOFTREBOOT $PulseMs $SoftWaitMs $PulseMs" }
    "Abort"       { "ABORT" }
    "Config"      { "CFG?" }
}

$opened = Open-VerifiedPort $Port
if (-not $opened) { throw "Could not verify 10M-USB-RST controller on $Port" }
$sp = $opened.Port
try {
    Write-Host "Device  : $($opened.Id)" -ForegroundColor Cyan

    if ($cmd -eq "ALL") {
        foreach ($q in @(@("Status ","STAT?"), @("Weather","ENV?"), @("GPS    ","GPS?"))) {
            $sp.WriteLine($q[1])
            $rx = $sp.ReadLine().Trim()
            Write-Host "$($q[0]) : $rx" -ForegroundColor Green
        }
    } elseif ($cmd -eq "SYNCW") {
        if ([string]::IsNullOrWhiteSpace($MountIp)) { throw "Specify -MountIp <10Micron IP> for SyncWeather" }
        $sp.WriteLine("ENV?")
        $rx = $sp.ReadLine().Trim()
        if ($rx -notlike "OK:*") { throw "Weather error: $rx" }
        $kv = @{}; foreach ($tok in ($rx.Substring(3) -split ',')) { $p = $tok -split '='; if ($p.Count -eq 2) { $kv[$p[0].Trim().ToUpperInvariant()] = $p[1].Trim() } }
        $tempVal = [Math]::Round([double]::Parse($kv['TEMP'], [System.Globalization.CultureInfo]::InvariantCulture), 1, [MidpointRounding]::AwayFromZero)
        if ($tempVal -eq 0.0) { $tempVal = 0.0 }
        $presVal = [double]::Parse($kv['PRES'], [System.Globalization.CultureInfo]::InvariantCulture)
        $tSign = if ($tempVal -ge 0) { "+" } else { "-" }
        $cT = [string]::Format([System.Globalization.CultureInfo]::InvariantCulture, ":SRTMP{0}{1:000.0}#", $tSign, [Math]::Abs($tempVal))
        $cP = [string]::Format([System.Globalization.CultureInfo]::InvariantCulture, ":SRPRS{0:0000.0}#", [Math]::Max(500.0, [Math]::Min(1200.0, $presVal)))
        $res = Send-MountTcpBatch $MountIp $MountPort @(
            @{ Cmd = $cT; Mode = 'Char' },
            @{ Cmd = $cP; Mode = 'Char' },
            @{ Cmd = ':GRTMP#'; Mode = 'Hash' },
            @{ Cmd = ':GRPRS#'; Mode = 'Hash' }
        )
        if ($res[0] -ne '1' -or $res[1] -ne '1') {
            throw "10Micron mount rejected weather update -> $cT (ack=$($res[0]), mount=$($res[2])), $cP (ack=$($res[1]), mount=$($res[3]))"
        }
        Write-Host "Synced to ${MountIp}:${MountPort} -> $cT (ack=$($res[0]), mount=$($res[2])), $cP (ack=$($res[1]), mount=$($res[3]))" -ForegroundColor Green
    } elseif ($cmd -eq "SYNCG") {
        if ([string]::IsNullOrWhiteSpace($MountIp)) { throw "Specify -MountIp <10Micron IP> for SyncGps" }
        $sp.WriteLine("GPS?")
        $rx = $sp.ReadLine().Trim()
        if ($rx -notlike "OK:FIX=1,*") { throw "GPS has no valid fix yet: $rx" }
        $kv = @{}; foreach ($tok in ($rx.Substring(3) -split ',')) { $p = $tok -split '='; if ($p.Count -eq 2) { $kv[$p[0].Trim().ToUpperInvariant()] = $p[1].Trim() } }
        $inv = [System.Globalization.CultureInfo]::InvariantCulture
        function ToDms([double]$deg, [bool]$two) {
            $sgn = if ($deg -ge 0) { "+" } else { "-" }; $a = [Math]::Abs($deg)
            $d = [int][Math]::Floor($a); $rm = ($a - $d) * 60; $m = [int][Math]::Floor($rm); $s = [int][Math]::Round(($rm - $m) * 60)
            if ($s -ge 60) { $s = 0; $m++ }; if ($m -ge 60) { $m = 0; $d++ }
            if ($two) { return [string]::Format($inv, "{0}{1:00}*{2:00}:{3:00}", $sgn, $d, $m, $s) }
            return [string]::Format($inv, "{0}{1:000}*{2:00}:{3:00}", $sgn, $d, $m, $s)
        }
        $latVal = [double]::Parse($kv['LAT'], $inv)
        $lonVal = [double]::Parse($kv['LON'], $inv)
        $alt = [Math]::Round([double]::Parse($kv['ALT'], $inv), 1, [MidpointRounding]::AwayFromZero)
        if ($alt -eq 0.0) { $alt = 0.0 }
        $cLat = ":St" + (ToDms $latVal $true) + "#"
        $cLon = ":Sg" + (ToDms (-$lonVal) $false) + "#"
        $aSgn = if ($alt -ge 0) { "+" } else { "-" }
        $cAlt = [string]::Format($inv, ":Sev{0}{1:0000.0}#", $aSgn, [Math]::Abs($alt))
        $res = Send-MountTcpBatch $MountIp $MountPort @(
            @{ Cmd = ':U2#'; Mode = 'None' },
            @{ Cmd = $cLat;  Mode = 'Char' },
            @{ Cmd = $cLon;  Mode = 'Char' },
            @{ Cmd = $cAlt;  Mode = 'Char' },
            @{ Cmd = ':Gt#'; Mode = 'Hash' },
            @{ Cmd = ':Gg#'; Mode = 'Hash' },
            @{ Cmd = ':Gev#'; Mode = 'Hash' }
        )
        if ($res[1] -ne '1' -or $res[2] -ne '1' -or $res[3] -ne '1') {
            throw "10Micron mount rejected GPS site update -> Lat=$($res[4]) (ack=$($res[1])), Lon=$($res[5]) (ack=$($res[2])), Alt=$($res[6])m (ack=$($res[3]))"
        }
        Write-Host "Synced GPS site to ${MountIp}:${MountPort} -> Lat=$($res[4]) (ack=$($res[1])), Lon=$($res[5]) (ack=$($res[2])), Alt=$($res[6])m (ack=$($res[3]))" -ForegroundColor Green
    } else {
        Write-Host "TX -> $cmd" -ForegroundColor Yellow
        $sp.WriteLine($cmd)
        $rx = $sp.ReadLine().Trim()
        Write-Host "RX <- $rx" -ForegroundColor Green

        if ($Action -notin @("Status", "Weather", "Gps", "Config")) {
            Start-Sleep -Milliseconds 100
            $sp.WriteLine("STAT?")
            $st = $sp.ReadLine().Trim()
            Write-Host "Status  : $st" -ForegroundColor Gray
        }
    }
} finally {
    if ($sp.IsOpen) { $sp.Close() }
    $sp.Dispose()
}
