# AstroSense Box (v1.3)

**Single-USB-C Remote Power/Reset Controller, Weather Station (BME280), GPS & Direct 10Micron Refraction Sync**  
*Designed by Patrick Wood — Built for the **10Micron GM1000HPS V2** (and compatible 10Micron HPS mounts)*

[![Version](https://img.shields.io/badge/version-1.3.1-0284c7?style=flat-square)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20%7C%20ASCOM%206.6%20%2F%207.x-1e3a8a?style=flat-square)](#quick-start-installation)
[![MCU](https://img.shields.io/badge/MCU-ATmega32U4%20Pro%20Micro%205V-15803d?style=flat-square)](#hardware--wiring)
[![License: MIT](https://img.shields.io/badge/license-MIT-475569?style=flat-square)](LICENSE)

---

## Overview

**AstroSense Box** combines four essential remote-observatory tools into a single **~\$35–\$45 DIY USB-C box** — with **zero COM port conflicts** alongside N.I.N.A. and **full galvanic isolation** from your 10Micron control box:

1. **Isolated 10Micron Mount Power, Smart ON/OFF & Reboot (`EXT. SWITCH`):** Galvanically isolated 5 V dry-contact relay wired across 3.5 mm TRS **Tip ↔ Ring** (`Sleeve = NC`) providing **live `TCP:3490` Mount Online/Offline detection**, **idempotent Smart Power ON / Graceful Power OFF** (never accidentally toggles an already-on mount off or an off mount on!), plus unconditional **Raw Power Pulse** and **Soft Reboot Cycles** that always work even if the mount is frozen — and an optional local pier momentary pushbutton.
2. **Live Weather Station (Bosch BME280):** Ambient Temperature (`°C` / `°F`), Barometric Pressure (`hPa`), Relative Humidity (`%`), and Dew Point (`°C` / `°F`) exposed to N.I.N.A. via `ASCOM.TenMicronReset.ObservingConditions`.
3. **Built-In GPS Receiver (NMEA 0183):** 5 V UART GPS (**Beitian `BE-220` M10 @ 38400 baud** or `BN-220` / `NEO-M8N` / `NEO-6M` @ 9600 baud — auto-baud detected automatically) providing Latitude, Longitude, Elevation, Satellites, HDOP, and UTC time.
4. **Direct 10Micron Ethernet Refraction & GPS Sync (`TCP Port 3490`):** Periodically pushes live BME280 Temperature (`:SRTMP`) and Pressure (`:SRPRS`) straight into the 10Micron internal atmospheric refraction model — with **tracking-safe `:Gstat#` deferral enabled by default** so updates never disturb an active unguided exposure — plus on-demand GPS site sync (`:St`, `:Sg`, `:Sev`) running seamlessly beside N.I.N.A.'s 10Micron ASCOM Telescope driver.

---

## Live Monitor GUI & Dark-Mode ASCOM Setup

Both the **ASCOM Switch** driver, **ASCOM ObservingConditions** driver, **System Tray Monitor**, and **TCP 3490 Mount Sync** run inside one single-process ASCOM Local Server (`ASCOM.TenMicronReset.Switch.exe`), sharing one USB-C COM port with zero conflicts.

| Live Monitor & Control Dashboard | Dark-Mode ASCOM Settings Dialog |
| :---: | :---: |
| ![AstroSense Box Live Monitor Dashboard](ascom-driver/dashboard_preview.png) | ![AstroSense Box ASCOM Settings](ascom-driver/ascom_settings_preview.png) |

**Dashboard Highlights:**
- One-click **`°C / °F`** primary unit toggle and rolling **`2h / 4h / 6h`** live telemetry trend graphs (Temperature, Dew Point Spread with dew-warning line, and Barometric Pressure)
- Auto-detect COM port pulldown with live Refresh
- Live **`MOUNT: ONLINE / OFFLINE`** status (`TCP:3490`) with **`Smart ON`**, **`Smart OFF`**, unconditional **`Raw Pulse`**, **`Reboot Mount`**, and instant **`ABORT`**
- One-click **Sync Weather Now** & **Sync GPS to Mount** over Ethernet TCP `3490`

---

## Hardware & Wiring

*(Approximate total build cost: ~\$35–\$45 USD)*

![AstroSense Box v1.2 Wiring Diagram](hardware/pro_micro_wiring_diagram.jpg)

| Qty | Part | Connection / Notes | Approx. Cost |
| :---: | :--- | :--- | :---: |
| 1 | **Pro Micro ATmega32U4 (5 V / 16 MHz, USB-C)** | Native USB CDC (zero DTR reset glitches) | $7 – $10 |
| 1 | **DC 5 V 1-Channel Optocoupler Isolated Relay Module** | `IN → D10`, `DC+ → +5V`, `DC- → GND`, **Jumper = `HIGH`** | $4 – $6 |
| 1 | **3.5 mm TRS Male Stereo Pigtail** | `COM → TIP`, `NO → RING`, **`SLEEVE = NC (DO NOT CONNECT)`** | $4 – $6 |
| 1 | **Bosch BME280 I2C Breakout (5 V tolerant)** | `SDA → D2`, `SCL → D3` (`0x76`/`0x77`; flags fake `0x58` BMP280) | $5 – $8 |
| 1 | **5 V UART GPS Module (`BE-220` M10, `BN-220`, or `NEO-M8N`)** | `TX → RXI (D0)`, `VCC → +5V`, `GND → GND`, `RX = NC` *(auto-baud 38400/9600)* | $12 – $15 |
| 1 | *(Optional)* **Round Momentary Pushbutton (NO)** | `D4` (`INPUT_PULLUP`) ↔ `GND` (local pier power switch) | $2 – $4 |
| 1 | **Shielded USB-C Data Cable** | Single cable supplies all 5 V power (~180 mA peak) & data | $4 – $6 |

Full spreadsheet BOM: [`hardware/V1_PARTS_LIST.csv`](hardware/V1_PARTS_LIST.csv) | Vector schematic: [`hardware/pro_micro_wiring_diagram.svg`](hardware/pro_micro_wiring_diagram.svg)

> **CRITICAL SAFETY RULES (READ BEFORE CONNECTING TO YOUR 10MICRON MOUNT):**
> 1. **Set the Relay Trigger Jumper to `HIGH` (`H`–`COM`).** In `LOW` mode, the relay can momentarily close during PC reboot or USB enumeration.
> 2. **Never connect the 3.5 mm TRS `SLEEVE` to USB `GND`.** Leave Sleeve completely disconnected and heat-shrunk to preserve galvanic isolation.
> 3. **Always complete Section 5 (Mandatory Bench Safety Verification) in [`USER_MANUAL.md`](USER_MANUAL.md)** before plugging into the 10Micron `EXT. SWITCH` port.

---

## 3D-Printable Observatory Enclosure

![AstroSense Box 3D Enclosure Preview](enclosure/astrosense_enclosure_preview.png)

- **Zero-support Matte White ASA / PETG design** (`enclosure/astrosense_box_base.stl`, `astrosense_box_lid.stl`, `astrosense_button_plug.stl`, ready-to-print Bambu Lab H2C `astrosense_box_bambu_h2c.3mf`, plus parametric OpenSCAD source `astrosense_box.scad`) — **Matte White / Light Gray (non-CF)** is strongly recommended to reflect pre-sunset/daytime sunlight so the enclosure never heat-soaks and skews BME280 refraction temperature readings!
- **Fully-enclosed, bottom-open rain & radiation snorkels** protecting the thermally baffled BME280 chamber from falling rain and dripping dew
- **Integrated rear `35.0 mm` dovetail/pier mounting flange** (`M6` / `¼"-20` + outer `M5` slots) and **dual underside `18 mm` Velcro / zip-tie strap tunnels**
- See [`enclosure/PRINT_GUIDE.md`](enclosure/PRINT_GUIDE.md) for recommended PETG/ASA print settings and hardware fasteners.

---

## Quick-Start Installation

### 1. Flash the Pro Micro Firmware (Zero External Libraries!)
1. Open [`firmware/TenMicronUsbReset/TenMicronUsbReset.ino`](firmware/TenMicronUsbReset/TenMicronUsbReset.ino) in **Arduino IDE 2.x**.
2. Select **Board:** `Arduino Leonardo` and your Pro Micro's COM port.
3. Click **Upload**. *(If you see `butterfly_recv`, double-tap `RST` to `GND` twice within 0.5 s right as `Uploading...` starts — full walkthrough in Section 4 of [`USER_MANUAL.md`](USER_MANUAL.md). BME280 I2C driver, auto-baud NMEA 0183 GPS parser, hardware I2C timeout, and 2 s AVR watchdog are all built-in with zero external libraries required.)*

### 2. Run on ANY Windows 10/11 PC (With or Without ASCOM!)
- **Option A — Universal Windows Installer (Recommended — [dist/AstroSense-Box-Installer-v1.3.1.exe](dist/AstroSense-Box-Installer-v1.3.1.exe)):** Works on **any Windows 10/11 PC** using only Windows' built-in `.NET Framework 4.8` (no Visual Studio needed):
  - If **ASCOM Platform 7.x or 6.6 SP2+** is installed: compiles and registers both ASCOM drivers (`Switch` with 5 channels including Smart ON/OFF + `ObservingConditions`) for N.I.N.A., plus the Live Monitor Dashboard, shortcuts, User Manual, and N.I.N.A. templates.
  - If **ASCOM Platform is not installed**: automatically installs in **Standalone Windows Mode** (Live Monitor Dashboard, BME280 weather + trend charts, GPS, Smart ON/OFF, Soft Reboot, and 10Micron TCP:3490 Ethernet sync). Re-run the installer anytime after installing ASCOM Platform to add N.I.N.A. drivers.
- **Option B — Zero-Install Portable App ([dist/AstroSense-Box-Monitor-Portable-v1.3.1.exe](dist/AstroSense-Box-Monitor-Portable-v1.3.1.exe)):** Double-click and run immediately on **any Windows 10/11 PC** (no installation, no Administrator UAC prompt, no ASCOM required — ideal for bench testing or running off a USB drive).
- **Option C — From Source Folder:** Double-click [`Install-AstroSense-Box.cmd`](Install-AstroSense-Box.cmd) (or run `ascom-driver/Build-And-Register.ps1 -Register`). *(Run `installer/Build-Standalone-Exe.ps1` on Windows to rebuild both `.exe` packages. Zero Pro Micro firmware reflash needed when upgrading from v1.2.1!)*

### 3. Configure N.I.N.A. & Import Sequencer Templates
- **N.I.N.A. → Equipment → Switch:** Select **`AstroSense Box — 10Micron Switch`**
- **N.I.N.A. → Equipment → Weather:** Select **`AstroSense Box — Weather (BME280)`**
- **N.I.N.A. Advanced Sequencer Templates:** Ready-to-import JSON templates for unattended Startup, Graceful Shutdown, and Soft Reboot are included in [`nina-templates/`](nina-templates/README.md).
- **10Micron Mount Settings:** See the **10Micron GM1000HPS V2 Mount Settings Checklist** in [`USER_MANUAL.md`](USER_MANUAL.md) (or printable [`AstroSense_Box_User_Manual.pdf`](AstroSense_Box_User_Manual.pdf)).

---

## Repository Structure

```text
├── README.md                                  # This overview page
├── USER_MANUAL.md                             # Complete User Manual & 10Micron Mount Checklist
├── AstroSense_Box_User_Manual.pdf             # Printable PDF User Manual
├── CHANGELOG.md                               # Version history
├── LICENSE                                    # MIT License
├── Install-AstroSense-Box.cmd                 # 1-click installer launcher from source
├── firmware/TenMicronUsbReset/
│   └── TenMicronUsbReset.ino                  # ATmega32U4 v1.2.2 firmware (zero libraries + 1200-baud auto-reset)
├── hardware/
│   ├── pro_micro_wiring_diagram.jpg           # High-res 3080×1880 ANSI/IEEE wiring diagram
│   ├── pro_micro_wiring_diagram.svg           # Editable vector wiring diagram
│   └── V1_PARTS_LIST.csv                      # Complete V1.2 Bill of Materials
├── enclosure/
│   ├── astrosense_box.scad                    # Parametric OpenSCAD enclosure source (Rev 1.2.1)
│   ├── astrosense_box_base.stl                # Base STL (bottom-open rain snorkels + flange)
│   ├── astrosense_box_lid.stl                 # Lid STL (debossed logo, zero supports)
│   ├── astrosense_button_plug.stl             # Snap-in front button hole plug STL
│   ├── astrosense_box_bambu_h2c.3mf           # Ready-to-print Bambu Lab H2C 3MF plate
│   ├── astrosense_enclosure_preview.png       # Rendered preview
│   └── PRINT_GUIDE.md                         # Print settings & assembly notes
├── ascom-driver/                              # C# ASCOM Local Server (Switch + ObservingConditions + GUI)
├── nina-templates/                            # N.I.N.A. 3.x Sequencer JSON templates (Smart ON/OFF + Raw + Soft Reboot)
├── installer/                                 # Standalone EXE builder, GUI installer & uninstaller
└── dist/
    ├── AstroSense-Box-Installer-v1.3.1.exe          # Universal Windows installer (ASCOM 7/6 or Standalone)
    └── AstroSense-Box-Monitor-Portable-v1.3.1.exe   # Zero-install, zero-UAC portable Windows app
```

---

## License

Released under the **MIT License** — see [`LICENSE`](LICENSE).  
*Disclaimer: Always bench-verify relay isolation and open-circuit state on boot with a multimeter before connecting any custom hardware to a 10Micron mount.*
