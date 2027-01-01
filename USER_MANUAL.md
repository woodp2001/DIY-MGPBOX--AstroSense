# AstroSense Box — Complete Step-by-Step User Manual
**10Micron GM1000HPS V2 Remote Power/Reset, Weather (BME280), GPS (BE-220) & Direct Ethernet Sync**  
*Software Rev 1.3.1 | Firmware Rev 1.2.2 | Hardware Rev 1.2.1 — Designed by Patrick Wood*  
*Official GitHub Repository:* [https://github.com/woodp2001/DIY-MGPBOX--AstroSense](https://github.com/woodp2001/DIY-MGPBOX--AstroSense)

> [!WARNING]
> **Mandatory Safety First:** Always complete **Section 5 (Bench Safety Verification)** with a multimeter **before** plugging the 3.5 mm TRS cable into your 10Micron GM1000HPS V2 `EXT. SWITCH` port. Never apply voltage to `EXT. SWITCH`, and always verify the relay trigger jumper is set to **HIGH (`H` + `COM`)**.

---

## Table of Contents
1. [System Overview & How It Works](#1-system-overview--how-it-works)
2. [Hardware Parts & Pin-by-Pin Wiring Reference](#2-hardware-parts--pin-by-pin-wiring-reference)
3. [Prerequisites (Software & Tools)](#3-prerequisites-software--tools)
4. [Step-by-Step: Flashing the Arduino Pro Micro](#4-step-by-step-flashing-the-arduino-pro-micro)
5. [Mandatory Bench Safety Verification (Before Plugging Into Mount)](#5-mandatory-bench-safety-verification-before-plugging-into-mount)
6. [Step-by-Step: Installing the Windows Software & ASCOM Drivers](#6-step-by-step-installing-the-windows-software--ascom-drivers)
7. [Verifying Both Drivers in ASCOM Diagnostics](#7-verifying-both-drivers-in-ascom-diagnostics)
8. [Using the Live Monitor & Control Dashboard](#8-using-the-live-monitor--control-dashboard)
9. [Understanding Local Station Pressure vs. Sea-Level Pressure](#9-understanding-local-station-pressure-vs-sea-level-pressure)
10. [Configuring the ASCOM Settings Dialog](#10-configuring-the-ascom-settings-dialog)
11. [Setting Up N.I.N.A. (Equipment & Sequencer Templates)](#11-setting-up-nina-equipment--sequencer-templates)
12. [10Micron GM1000HPS V2 Mount Settings Checklist](#12-10micron-gm1000hps-v2-mount-settings-checklist)
13. [Serial ASCII Protocol & Command-Line Testing Reference](#13-serial-ascii-protocol--command-line-testing-reference)
14. [Troubleshooting & FAQ](#14-troubleshooting--faq)

---

## 1. System Overview & How It Works

The **AstroSense Box** combines four observatory tools over **one single USB-C cable** to your Windows PC, with full galvanic isolation for your mount and zero COM-port conflicts with **N.I.N.A.**:

1. **Isolated 10Micron Remote Power & Soft-Reboot Controller (`EXT. SWITCH`):**
   - Uses a dry-contact 5 V optocoupler-isolated relay across a 3.5 mm TRS plug (**Tip ↔ Ring**; **Sleeve completely disconnected**).
   - Performs momentary **Power ON / Graceful Linux Shutdown** pulses (`1.5 s` default) and autonomous **Soft Reboot Cycles** (`1.5 s` shutdown pulse → `35 s` cooldown wait → `1.5 s` boot pulse) with a **4.0-second hardware/firmware safety ceiling** so the relay can never get stuck closed.
2. **Bosch BME280 Environmental Sensor (I2C):**
   - Measures ambient **Temperature (°C / °F)**, **Relative Humidity (%)**, **Local Station Pressure (hPa)**, and **Dew Point (°C / °F)** with Dew Spread alerts and 2h/4h/6h trend charts.
   - Exposed to N.I.N.A. via `ASCOM.TenMicronReset.ObservingConditions` (`IObservingConditionsV2`).
3. **Built-In Multi-Constellation GPS Receiver (Beitian BE-220 / NMEA 0183):**
   - Tracks GPS, Galileo, BeiDou, and GLONASS simultaneously (often locking indoors through wood-frame roofs/windows).
   - Firmware auto-detects baud rate (`38400` for BE-220/M10, `9600` for BN-220/NEO-6M/M8N, plus `115200` and `4800`).
4. **Direct 10Micron Ethernet Refraction & Site Sync (`TCP Port 3490`):**
   - Automatically pushes live BME280 **Temperature** (`:SRTMP`) and **Local Station Pressure** (`:SRPRS`) directly to your GM1000HPS V2 refraction model over your LAN, plus on-demand GPS site sync (`:St`, `:Sg`, `:Sev`), running safely alongside N.I.N.A.'s 10Micron Telescope driver.

### Single-Process Port Sharing (Zero COM Conflicts)
Windows allows only one process at a time to open a serial `COM` port. AstroSense Box runs as a **single-process ASCOM Local Server** (`ASCOM.TenMicronReset.Switch.exe`) that simultaneously serves:
- `ASCOM.TenMicronReset.Switch` *(N.I.N.A. Switch tab & Advanced Sequencer)*
- `ASCOM.TenMicronReset.ObservingConditions` *(N.I.N.A. Weather tab & FITS headers)*
- The **Live Monitor & Control Dashboard GUI** & System Tray icon
- The background **10Micron TCP `3490` Refraction Sync** timer

All four share **one single USB-C COM port** cleanly inside one process.

---

## 2. Hardware Parts & Pin-by-Pin Wiring Reference

### Hardware Components
- **Microcontroller:** Pro Micro ATmega32U4 (**5 V / 16 MHz**, USB-C)
- **Relay Module:** DC 5 V 1-Channel Optocoupler-Isolated Relay (**Trigger jumper MUST be on `H` + `COM` for High-Level Trigger**)
- **Weather Sensor:** Genuine **Bosch BME280** 5 V I2C breakout *(auto-detects `0x76` or `0x77`; firmware detects and rejects fake BMP280 `0x58` chips that lack humidity)*
- **GPS Receiver:** **Beitian BE-220** (u-blox M10, 38400 baud default) — also compatible with BN-220, NEO-M8N, and NEO-6M (9600 baud)
- **Mount Cable:** 3.5 mm TRS stereo pigtail (**Tip** and **Ring** only; **Sleeve** insulated and floating)
- **Optional Local Pier Button:** Normally-open momentary push-button *(recommended because plugging into the GM1000HPS V2 `EXT. SWITCH` jack disables the control box's front rocker switch)*

### Wiring Diagram

![AstroSense Box Wiring Diagram](hardware/pro_micro_wiring_diagram.jpg)

### Pin-by-Pin Connection Table

| Subsystem | Module Pin | Pro Micro Pin | Notes |
| :--- | :--- | :--- | :--- |
| **5 V Relay Module** | `VCC` | `VCC` (+5 V) | 5 V power rail |
| | `GND` | `GND` | Common digital ground |
| | `IN` | **`D10`** | Firmware drives `D9` (ARM) + `D10` (TRIG); connect Relay `IN` to `D10` |
| | Trigger Jumper | **`H` + `COM`** | **CRITICAL:** Must be High-Level Trigger so relay stays OPEN at boot |
| **3.5 mm TRS (`EXT. SWITCH`)** | **Tip** | Relay **`COM`** | Dry contact only — **NO connection to Pro Micro GND!** |
| | **Ring** | Relay **`NO`** | Normally Open — shorted to Tip only during timed pulse |
| | **Sleeve** | **UNCONNECTED** | Insulate with heat-shrink/tape; leave completely floating |
| **Bosch BME280 (I2C)** | `VCC` / `VIN` | `VCC` (+5 V) | Use a 5 V-compatible breakout with onboard regulator |
| | `GND` | `GND` | Ground |
| | `SDA` | **`Pin 2`** | ATmega32U4 Hardware I2C SDA |
| | `SCL` | **`Pin 3`** | ATmega32U4 Hardware I2C SCL |
| **Beitian BE-220 GPS (UART)** | `VCC` | `VCC` (+5 V) | BE-220 supports 3.6 V – 5.5 V; ceramic patch antenna faces **UP** |
| | `GND` | `GND` | Verify against PCB silkscreen (JST wire colors vary!) |
| | **`TX`** | **`RXI` (Pin 0)** | Hardware `Serial1` RX (3.3 V TTL TX is safe into 5 V RXI) |
| | `RX` | **UNCONNECTED** | Receive-only; prevents 5 V logic from entering 3.3 V GPS RX |
| **Manual Pier Button *(Optional)*** | Lead 1 | **`Pin 4`** | Internal pull-up (`INPUT_PULLUP`); short press = pulse/abort; 3 s hold = abort & clear fault |
| | Lead 2 | `GND` | Ground |

---

## 3. Prerequisites (Software & Tools)

Install these on your Windows 10/11 observatory PC:

1. **ASCOM Platform 7.x** *(recommended)* or **ASCOM Platform 6.6 SP2+** — [https://ascom-standards.org/](https://ascom-standards.org/) *(Required for N.I.N.A. Switch & Weather drivers; **optional** if you only want the Standalone Windows Dashboard + 10Micron TCP:3490 sync on a non-ASCOM PC)*
2. **Arduino IDE 2.x** — [https://www.arduino.cc/en/software](https://www.arduino.cc/en/software) *(only needed when flashing or updating the Pro Micro)*
3. **.NET Framework 4.8** — already built into Windows 10/11 *(no Visual Studio required)*
4. **N.I.N.A.** + your standard **10Micron ASCOM Telescope Driver** *(for automated imaging)*
5. **AstroSense Box Files (Firmware & Windows Installer)** — Download from [https://github.com/woodp2001/DIY-MGPBOX--AstroSense](https://github.com/woodp2001/DIY-MGPBOX--AstroSense):
   - Click the green **`<> Code` → `Download ZIP`** button and extract it to a folder on your PC *(recommended — includes the Arduino firmware, Windows installer, wiring diagrams, BOM, and N.I.N.A. templates)*, **or**
   - Download individual files directly from the **`firmware/`** and **`dist/`** folders (or the **Releases** sidebar).

> [!NOTE]
> **Zero External Arduino Libraries Required:** Bosch BME280 calibration/compensation math, Magnus-Tetens dew point calculation, and checksummed NMEA 0183 GPS parsing are all built directly into `TenMicronUsbReset.ino`. You do **not** need to install Adafruit, SparkFun, or TinyGPS libraries.

---

## 4. Step-by-Step: Flashing the Arduino Pro Micro

Follow these steps carefully to flash `TenMicronUsbReset.ino` onto your **Pro Micro (5 V / 16 MHz, USB-C)**:

### Step 4.1 — Close Anything Holding the COM Port
Before opening Arduino IDE, make sure **no other app** is using the Pro Micro's COM port:
- Close **AstroSense Box Dashboard** — AND check the **Windows System Tray** (bottom-right near the clock): if the cyan AstroSense star icon is present, right-click it and click **Exit** (or close it via Task Manager).
- Close **N.I.N.A.**, **ASCOM Diagnostics**, and any serial terminal (PuTTY, etc.).

### Step 4.2 — Connect the Pro Micro
1. Plug the Pro Micro into your PC using a **USB-C data cable** *(many USB-C charging cables lack data wires and will not appear in Windows)*.
2. *(Optional check)* Press `Win + X` → **Device Manager** → expand **Ports (COM & LPT)**. Confirm a COM port appears (e.g., `Arduino Leonardo (COM5)` or `USB Serial Device (COM5)`).

### Step 4.3 — Download & Open the Arduino Firmware Sketch
1. **Get the firmware** from GitHub:
   - Go to [https://github.com/woodp2001/DIY-MGPBOX--AstroSense](https://github.com/woodp2001/DIY-MGPBOX--AstroSense), click **`<> Code` → `Download ZIP`**, and extract the ZIP folder on your PC.
   - *(Direct link to the firmware folder on GitHub: [firmware/TenMicronUsbReset](https://github.com/woodp2001/DIY-MGPBOX--AstroSense/tree/main/firmware/TenMicronUsbReset) — if downloading just `TenMicronUsbReset.ino` individually, save it inside a folder named `TenMicronUsbReset`.)*
2. Launch **Arduino IDE 2.x**.
3. Click **File → Open...** and navigate to:
   ```text
   firmware\TenMicronUsbReset\TenMicronUsbReset.ino
   ```
   *(Always keep `TenMicronUsbReset.ino` inside a folder named `TenMicronUsbReset` — Arduino IDE requires the folder name and `.ino` filename to match.)*
4. Confirm **line 49** near the top of the sketch is uncommented:
   ```cpp
   #define BOARD_PRO_MICRO
   ```
   *(This enables the Pro Micro's onboard RX status LED on Pin 17. Only comment this out if using an Arduino Nano/Micro with a Pin 13 LED.)*

### Step 4.4 — Configure Arduino IDE Board & Port
1. Go to **Tools → Board → Arduino AVR Boards → `Arduino Leonardo`**.
   - **Why `Arduino Leonardo`?** Standard 5 V / 16 MHz Pro Micro boards use the ATmega32U4 chip with the 16 MHz Leonardo bootloader and compile with built-in AVR support (no third-party board manager URL required).
   - **Warning:** Do **not** select a 3.3 V / 8 MHz board profile for a 5 V / 16 MHz Pro Micro—flashing the wrong clock speed breaks USB auto-reset until recovered with a double-tap reset.
2. Go to **Tools → Port** and select your Pro Micro's COM port (e.g., `COM5 (Arduino Leonardo)`).
3. *(Recommended)* Go to **File → Preferences** and check **Show verbose output during: `upload`**, then click **OK**. This makes the bootloader scan easy to see if you need a manual reset.

### Step 4.5 — Compile (Verify) First
1. Click the **Verify** button (✓ checkmark in the top-left toolbar).
2. Confirm it compiles with zero errors and prints memory usage similar to:
   ```text
   Sketch uses ~20,600 bytes (71%) of program storage space. Maximum is 28672 bytes.
   Global variables use ~1,100 bytes (43%) of dynamic memory...
   ```

### Step 4.6 — Upload the Firmware
1. Click the **Upload** button (→ right-arrow icon in the top-left toolbar).
2. Watch the bottom Output console. In most cases, Arduino IDE triggers the 1200 bps reset automatically and finishes with **`Done uploading.`**

### Step 4.7 — If Upload Fails with `butterfly_recv` (Pro Micro Double-Tap Bootloader)
ATmega32U4 Pro Micro boards occasionally miss the automatic USB reset timing (producing `Error: butterfly_recv(pgm, &c, 1) failed` / `exit status 1`). This manual reset method works **every time**:

1. Confirm **AstroSense Box** (including the System Tray icon) and **Serial Monitor** are closed.
2. Have a small jumper wire or metal tweezers ready next to the Pro Micro's **`RST`** and **`GND`** pins.
3. Click **Upload** (→) in Arduino IDE.
4. Watch the bottom Output pane. The **instant** compiling finishes and prints `Sketch uses ... bytes` / switches to **`Uploading...`** (or starts printing `PORTS {COM...}`):
   - **Briefly touch `RST` to `GND` TWICE in under 0.5 seconds** (a quick double-tap).
   - *(Why twice? A single tap gives a ~0.75 s bootloader window; a double-tap opens an **8-second bootloader window** so Arduino IDE catches it cleanly.)*
5. Within 2–3 seconds, `avrdude` will flash the board and display **`Done uploading.`**

### Step 4.8 — Verify Status LED & Live Serial Telemetry
1. **Check the onboard Pro Micro RX LED:**
   - **Slow brief blink every 2 seconds:** Idle & ready (relay OPEN — safe).
   - **Solid ON:** Relay actively closed during a timed pulse.
   - **Medium blink (0.4 s):** Waiting between OFF and ON pulses during a Soft Reboot cycle.
   - **Fast blink (0.1 s):** 4.0-second hardware safety fault triggered (send `ABORT` or hold manual button 3 s to clear).
2. **Test commands in Serial Monitor:**
   - Open **Tools → Serial Monitor** in Arduino IDE.
   - Set the baud rate dropdown to **`115200 baud`** and line ending to **`Newline`**.
   - Type each command and press **Enter**:

   | Command | Expected Reply | What It Confirms |
   | :--- | :--- | :--- |
   | `ID?` | `OK:10M-USB-RST,1.2.2` | Firmware running & USB serial healthy |
   | `STAT?` | `OK:STATE=IDLE,RLY=0,REM=0,ERR=0` | FSM idle, relay OPEN, no faults |
   | `ENV?` | `OK:TEMP=21.55,PRES=977.02,HUM=47.29,DEWP=9.85,AGE=...,SENS=BME280` | Genuine Bosch BME280 working on I2C |
   | `GPS?` | `OK:FIX=0,...` or `OK:FIX=1,LAT=...,LON=...,ALT=...,SATS=12,HDOP=...,UTC=...,AGE=...` | BE-220 auto-baud locked (`38400` baud) & NMEA parsing cleanly |

3. **CRITICAL:** **Close Arduino Serial Monitor** (and Arduino IDE) before opening AstroSense Box or ASCOM!

---

## 5. Mandatory Bench Safety Verification (Before Plugging Into Mount)

Do **not** plug the 3.5 mm TRS cable into your 10Micron GM1000HPS V2 until **all five checks pass**:

| # | Bench Test | Expected Safe Result |
| :---: | :--- | :--- |
| **1** | **Relay Jumper Check** | Jumper on the 5 V relay board is firmly on **`H` + `COM`** (High-Level Trigger). |
| **2** | **3.5 mm TRS Pinout** | Multimeter continuity: **TIP** ↔ Relay `COM`; middle **RING** ↔ Relay `NO`; **SLEEVE** insulated with heat-shrink/tape and disconnected from everything. |
| **3** | **Galvanic Isolation Check** | Multimeter resistance: **TIP ↔ Pro Micro `GND` = `OL`** (infinite); **RING ↔ Pro Micro `GND` = `OL`**. |
| **4** | **USB Plug-In Boot Safety** | Hold multimeter across **TIP ↔ RING** while plugging in USB-C. Relay must **NOT** click; meter must remain **`OL`** throughout boot. |
| **5** | **Pulse Continuity Check** | Send a bench test pulse (`1500 ms`): meter beeps/reads `~0 Ω` across **TIP ↔ RING** for 1.5 s, then returns to **`OL`**. |

---

## 6. Step-by-Step: Installing the Windows Software & ASCOM Drivers

No Visual Studio installation is required, and AstroSense Box runs on **any Windows 10/11 PC** using Windows' built-in `.NET Framework 4.x`:
- **On Observatory PCs with ASCOM Platform 7.x or 6.6:** The Universal Installer compiles the `Preferred32Bit` ASCOM Local Server, installs into `C:\Program Files\AstroSense Box\`, registers both 64-bit and 32-bit COM/DCOM entries for N.I.N.A., creates shortcuts, and registers an Add/Remove Programs uninstaller.
- **On Any Windows PC without ASCOM installed:** Either run **`AstroSense-Box-Monitor-Portable-v1.3.1.exe`** directly (zero install, zero Admin/UAC required) or run **`AstroSense-Box-Installer-v1.3.1.exe`**, which automatically installs in **Standalone Windows Mode** (Live Monitor Dashboard, BME280 weather + trend charts, GPS, Smart ON/OFF, Soft Reboot, and 10Micron TCP:3490 sync). Re-run the installer anytime after installing ASCOM Platform to add N.I.N.A. drivers.

### Option A — Universal Graphical Installer (Recommended)
1. **Download the Windows Installer (or Portable App):**
   - **Universal Installer:** **`AstroSense-Box-Installer-v1.3.1.exe`** ([Direct download](https://github.com/woodp2001/DIY-MGPBOX--AstroSense/raw/main/dist/AstroSense-Box-Installer-v1.3.1.exe))
   - **Zero-Install Portable App (No ASCOM / No Admin needed):** **`AstroSense-Box-Monitor-Portable-v1.3.1.exe`** ([Direct download](https://github.com/woodp2001/DIY-MGPBOX--AstroSense/raw/main/dist/AstroSense-Box-Monitor-Portable-v1.3.1.exe))
   - **Or browse the repo:** Open [https://github.com/woodp2001/DIY-MGPBOX--AstroSense](https://github.com/woodp2001/DIY-MGPBOX--AstroSense) → open **`dist/`** → download the `.exe` *(or grab it from the **Releases** sidebar)*.
   - *(If you already extracted the full GitHub ZIP, both `.exe` files are inside the `dist\` folder. You do **not** need to run the `.ps1` scripts inside `installer\`.)*
2. Close any running **AstroSense Box** window (and right-click → **Exit** its System Tray icon if running), plus **ASCOM Diagnostics** and **N.I.N.A.**
3. Double-click **`AstroSense-Box-Installer-v1.3.1.exe`** *(or `Install-AstroSense-Box.cmd` if installing from the extracted ZIP folder)*.
4. Approve the Windows UAC Administrator prompt if prompted.
5. Confirm your detected mode (`ASCOM Platform 7.x`, `6.x`, or `Standalone Windows Mode`) and install folder (`C:\Program Files\AstroSense Box`), then click **Install**.
6. Click **Finish** — the **Live Monitor & Control Dashboard** launches automatically at normal user privilege so N.I.N.A. and ASCOM Diagnostics share the process seamlessly.

### Option B — Command-Line Build & Register (Advanced)
1. Open **Windows PowerShell as Administrator**.
2. Run:
   ```powershell
   cd <project-folder>\ascom-driver
   powershell -ExecutionPolicy Bypass -File .\Build-And-Register.ps1 -Register
   ```
   *(Add `-Platform6` only if running legacy ASCOM Platform 6.6.)*

Both methods register two ASCOM drivers sharing one Local Server process:
- **`ASCOM.TenMicronReset.Switch`** — *AstroSense Box — 10Micron Switch* (`ISwitchV3`)
- **`ASCOM.TenMicronReset.ObservingConditions`** — *AstroSense Box — Weather (BME280)* (`IObservingConditionsV2`)

### Uninstalling
Open **Windows Settings → Apps → Installed Apps → `AstroSense Box (10Micron GM1000HPS V2)` → Uninstall** (or use the Start Menu **Uninstall AstroSense Box** shortcut).

---

## 7. Verifying Both Drivers in ASCOM Diagnostics

Before configuring N.I.N.A., verify both drivers work cleanly in **ASCOM Diagnostics**:

1. Open **ASCOM Diagnostics** from the Windows Start Menu.
2. Click **Choose Device → Choose and Connect to Device**.
3. **Test the Switch Driver:**
   - Select Device Type: **`Switch`**.
   - Click **Choose** → select **`AstroSense Box — 10Micron Switch`**.
   - Click **Properties...** → the dark-mode **AstroSense Box — ASCOM Settings** window opens immediately. Leave **COM Port** on `Auto-Detect` (or pick your COM port) and click **OK**.
   - Click **Connect** → verify connection succeeds and all **5 switch channels** appear (`Power Pulse (ON/OFF)`, `Soft Reboot Cycle`, `Relay Contact State`, `Mount Online (TCP:3490)`, and `Mount Power (Smart ON/OFF)`).
   - Click **Disconnect**.
4. **Test the Weather Driver:**
   - Select Device Type: **`ObservingConditions`**.
   - Click **Choose** → select **`AstroSense Box — Weather (BME280)`**.
   - Click **Properties...** → confirm settings open cleanly, then click **OK**.
   - Click **Connect** → verify live **Temperature (°C)**, **Humidity (%)**, **Pressure (hPa)**, and **Dew Point (°C)** appear.
   - Click **Disconnect** and close ASCOM Diagnostics.

---

## 8. Using the Live Monitor & Control Dashboard

![AstroSense Box Live Monitor Dashboard](ascom-driver/dashboard_preview.png)

### Opening & Closing the Dashboard
- **Standalone:** Double-click the **AstroSense Box** Desktop shortcut.
- **While N.I.N.A. is running:** Double-click the **cyan AstroSense star icon in the Windows System Tray** (or double-click the Desktop shortcut). It opens the *same* running Local Server window with zero COM port conflict.
- **Closing (`X`):**
  - If **N.I.N.A. / ASCOM is connected**, clicking `X` hides the window back to the System Tray without interrupting your imaging session.
  - If **standalone**, clicking `X` disconnects cleanly and exits.
- **Exiting cleanly (e.g., before flashing Arduino):** Right-click the cyan AstroSense star icon in the Windows System Tray and click **Exit AstroSense Box** (if an ASCOM client such as N.I.N.A. is active, it asks to confirm before releasing the COM port).

### Dashboard Sections
1. **Top Connection Bar:**
   - **`COM Port`:** Leave on **`Auto-Detect (Recommended)`** so Windows COM port renumbering never breaks it, or pin a specific `COMx` port for instant connection.
   - **`Refresh` / `Connect` / `Disconnect`:** Rescan ports or attach/detach the Dashboard.
   - **`Units: °C` / `Units: °F`:** Toggles Temperature, Dew Point, Dew Spread, and the Live Trend Graphs immediately between Celsius and Fahrenheit.
   - **`Settings...`:** Opens the ASCOM Settings dialog.
2. **Weather Tiles & Rolling Trend Graphs (`2h` / `4h` / `6h`):**
   - Displays **Temperature**, **Humidity** (`BME280`), **Pressure (hPa)**, and **Dew Point + Spread** (`Green` ≥ 3.5 °C safe, `Amber` 1.5–3.5 °C watch heaters, `Red` < 1.5 °C dew risk).
   - Three sparklines track Temperature, Dew Spread (with red dashed warning line), and Barometric Pressure with rising/falling deltas.
3. **GPS Receiver Panel (Beitian BE-220):**
   - Shows **`3D FIX LOCKED (12 SATS)`** (green) or **`SEARCHING SATELLITES`** (amber), plus **Latitude**, **Longitude**, **Elevation (m)**, **Satellites**, **HDOP**, and **UTC Time**.
   - *Note on `12` satellites:* The BE-220 (u-blox M10) tracks 4 constellations simultaneously and often locks indoors; per the NMEA `$GNGGA` spec, u-blox caps the reported `SATS` field at `12` even when tracking more satellites internally.
   - *BE-220 onboard LEDs:* **Blue LED** flashes 1×/sec when transmitting NMEA data; **Red LED** flashes when a 3D satellite fix is locked.
4. **Mount Power & Reboot Control (`EXT. SWITCH`):**
   - **`Smart ON (If Offline)`:** Probes your 10Micron mount on `TCP:3490` first — sends a 1.5 s boot pulse **only if the mount is OFFLINE** (safe no-op if already ON).
   - **`Smart OFF (If Online)`:** Confirms first, probes `TCP:3490`, and sends a 1.5 s graceful shutdown pulse **only if the mount is ONLINE** (safe no-op if already OFF).
   - **`Raw Pulse (Toggle)`:** Unconditional 1.5 s momentary relay closure (always works even if Mount IP isn't configured or the mount is frozen on Ethernet).
   - **`Reboot Mount (Soft Cycle)`:** Unconditional recovery cycle — confirms first, sends a 1.5 s shutdown pulse, waits 35 s for the 10Micron control box to power down, then sends a 1.5 s boot pulse (works whether the mount is currently online/connected or hung).
   - **`ABORT / OPEN RELAY`:** Immediate, no-confirmation emergency stop that opens the relay and cancels any active sequence.
5. **10Micron Direct Ethernet Sync (`TCP Port 3490`):**
   - Displays a live **`MOUNT: ONLINE (TCP:3490)`** (green) or **`MOUNT: OFFLINE`** (amber) status badge alongside your configured Mount IP and last sync result.
   - **`Push Weather Now`:** Sends live BME280 Temperature (`:SRTMP`) and Local Station Pressure (`:SRPRS`) to the mount immediately.
   - **`Sync GPS Site`:** Enabled only when a valid 3D GPS fix (`FIX=1`) is locked; confirms before pushing GPS Latitude (`:St`), Longitude (`:Sg`, automatically converted to 10Micron `+` West / `−` East), and Elevation (`:Sev`) to the mount.

---

## 9. Understanding Local Station Pressure vs. Sea-Level Pressure

If you compare the Dashboard's **Pressure** tile (for example, `976.9 hPa` at ~1,300 ft / 400 m elevation) to a local weather app or airport report (~`1025 hPa`), AstroSense Box will read lower—**this is normal and required for your telescope.**

- **Weather apps** report **sea-level-adjusted pressure**, which artificially adds the weight of an imaginary column of air *below* your observatory down to sea level.
- **Your BME280** measures **true local (station) pressure** at your physical altitude (pressure drops ~11.5 hPa per 100 m / ~35 hPa per 1,000 ft).
- **What telescopes need:** Atmospheric refraction bends starlight based on the **actual air density at your telescope's aperture**. Both **10Micron's refraction model (`:SRPRS`)** and the **ASCOM `IObservingConditions.Pressure` specification** explicitly require **unadjusted local station pressure in hPa**. Feeding sea-level pressure into a 10Micron mount degrades unguided pointing and tracking accuracy.

---

## 10. Configuring the ASCOM Settings Dialog

Open this from **`Settings...`** in the Dashboard, or via the **gear icon** in N.I.N.A. / **Properties...** in ASCOM Diagnostics:

![AstroSense Box ASCOM Settings Dialog](ascom-driver/ascom_settings_preview.png)

1. **USB Serial Connection:** Keep on **`Auto-Detect`** (or choose a fixed `COMx` port). Click **Auto-Detect** to verify the hardware handshake immediately.
2. **10Micron EXT. SWITCH Timings (ms):**
   - **Power Toggle Pulse:** `1500 ms` default (valid `500–3500 ms`; hard 4.0 s firmware safety fuse).
   - **Soft Reboot Wait:** `35000 ms` default (valid `15000–90000 ms`).
   - Click **Write Timings to Device EEPROM** to store these defaults inside the Pro Micro so the optional physical pier button uses the same timings.
3. **10Micron Direct Ethernet Sync (`TCP Port 3490`):**
   - **Mount IP:** Enter your GM1000HPS V2 static LAN IP (e.g., `192.168.1.50`).
   - **Port:** Leave at **`3490`**.
   - **Auto-sync Temp & Pressure every `[60]` sec:** Enable for automatic background refraction updates while connected.
   - **Skip auto-sync while mount is tracking (`:Gstat#` — enabled by default):** Checks `:Gstat#` before sending `:SRTMP` / `:SRPRS` and defers automatically whenever the mount is tracking (`0`, `9`, or `10`) so long unguided sub-exposures are never disturbed by mid-frame refraction steps — then pushes automatically when parked, idle, or slewing between targets.
   - Use **Push Weather Now** / **Sync GPS Site** to push immediately at any time.
4. **Bench Diagnostics & Logging:**
   - **Query Status/Env/GPS:** Displays raw firmware telemetry in a popup.
   - **Enable ASCOM Trace Logging:** Saves timestamped logs to `%USERPROFILE%\Documents\ASCOM\Logs YYYY-MM-DD\ASCOM.TenMicronReset.Switch.*.txt`.
5. Click **OK** to save.

---

## 11. Setting Up N.I.N.A. (Equipment & Sequencer Templates)

In N.I.N.A., configure all three equipment tabs:

1. **Equipment → Telescope:** Keep your normal **10Micron ASCOM Telescope Driver** connected as usual. *(AstroSense Box's brief ~50 ms TCP `3490` weather pushes run concurrently with N.I.N.A. without conflict.)*
2. **Equipment → Switch:**
   - Select **`AstroSense Box — 10Micron Switch`**.
   - Click the gear icon once to verify your Mount IP & Auto-Sync settings, click **OK**, then click **Connect**.
   - Available Switch channels:

   | Channel | Name | Access | Behavior |
   | :---: | :--- | :---: | :--- |
   | **0** | `Power Pulse (ON/OFF)` | Read/Write | **Unconditional raw toggle:** Set `ON` → 1.5 s momentary pulse (works even if mount is frozen). Set `OFF` → Aborts. |
   | **1** | `Soft Reboot Cycle` | Read/Write | **Unconditional cycle boot:** Set `ON` → 1.5 s OFF → 35 s wait → 1.5 s ON (works whether connected or frozen). Set `OFF` → Aborts. |
   | **2** | `Relay Contact State` | Read-Only | Live physical relay contact (`True` = Closed, `False` = Open). |
   | **3** | `Mount Online (TCP:3490)` | Read-Only | Live 10Micron Ethernet reachability (`True` = Online, `False` = Offline or IP not set). |
   | **4** | `Mount Power (Smart ON/OFF)` | Read/Write | **Idempotent Smart Power** *(requires Mount IP in Settings)*: Set `ON` (`1.0`) → boots only if Offline (no-op if already Online); Set `OFF` (`0.0`) → graceful shutdown only if Online (no-op if already Offline). |

3. **Equipment → Weather:**
   - Select **`AstroSense Box — Weather (BME280)`** and click **Connect**.
   - Shares the same USB-C COM port with Switch and feeds Temperature, Humidity, Station Pressure, and Dew Point into N.I.N.A. and your FITS headers.
4. **Pre-Built N.I.N.A. 3.x Sequencer Templates:**
   - Located in `C:\Program Files\AstroSense Box\nina-templates\` (and the project's `nina-templates\` folder):
     - **`AstroSense_10Micron_SmartStartup.json`** *(Recommended for remote observatories)* — uses Switch `4` (`Value = 1.0`) so Startup never accidentally shuts down an already-ON mount.
     - **`AstroSense_10Micron_SmartShutdown.json`** *(Recommended for remote observatories)* — parks, disconnects Telescope, and uses Switch `4` (`Value = 0.0`) so Shutdown never accidentally boots an already-OFF mount.
     - **`AstroSense_10Micron_SoftReboot.json`** — parks, disconnects Telescope, triggers unconditional Switch `1` (`Soft Reboot Cycle`), waits `95 s`, and reconnects Telescope.
     - `AstroSense_10Micron_Startup.json` & `AstroSense_10Micron_Shutdown.json` — raw Switch `0` toggle templates for setups without a configured Mount IP.
   - Copy them into your N.I.N.A. Sequence Templates folder to drag-and-drop automated power-on, dawn shutdown, or reboot recovery into your Advanced Sequencer.

---

## 12. 10Micron GM1000HPS V2 Mount Settings Checklist

Verify these four settings on the 10Micron handpad (or Virtual Handpad):

1. **Static LAN IP (`MENU → Settings → Network`):** Assign a fixed IP (or router DHCP reservation) so the IP entered in AstroSense Box never changes. TCP Port `3490` is always enabled by default.
2. **Refraction Model (`MENU → Local Data → Refraction → Show Current`):** After clicking **Push Weather Now**, verify your live BME280 Temperature (°C) and local Station Pressure (hPa) appear immediately. Keep `Dual Axis Tracking = ON` (`MENU → Align → Model`) and leave any physical GPS-port meteo sensor set to **None/OFF** so nothing overwrites the TCP `3490` updates.
3. **`EXT. SWITCH` Power Behavior:** Leave the mount's **24 V DC supply ON** — AstroSense Box puts the mount cleanly into standby/off via `EXT. SWITCH` rather than cutting 24 V DC. Remember that inserting the 3.5 mm plug disables the control box's front rocker switch; use the Dashboard, N.I.N.A., or the optional pier button on Pin 4 instead.
4. **Clock (`MENU → Local Data → Clock`):** Keep NTP or PC clock sync enabled for exact UTC after reboots.

---

## 13. Serial ASCII Protocol & Command-Line Testing Reference

### USB Serial Protocol (`115200 8N1`, LF `\n`-terminated)

| Command | Response |
| :--- | :--- |
| `ID?` | `OK:10M-USB-RST,1.2.2` |
| `STAT?` | `OK:STATE=<IDLE\|PULSE\|SOFTREBOOT_OFF\|SOFTREBOOT_WAIT\|SOFTREBOOT_ON>,RLY=<0\|1>,REM=<ms>,ERR=<0\|1>` |
| `ENV?` | `OK:TEMP=<C>,PRES=<hPa>,HUM=<RH%>,DEWP=<C>,AGE=<ms>,SENS=BME280` |
| `GPS?` | `OK:FIX=<0\|1>,LAT=<deg>,LON=<deg>,ALT=<m>,SATS=<n>,HDOP=<v>,UTC=<iso>,AGE=<ms>` |
| `PULSE [ms]` | `OK:PULSE` *(default 1500 ms; range 500–3500 ms)* |
| `SOFTREBOOT [off] [wait] [on]` | `OK:SOFTREBOOT` *(default 1500 / 35000 / 1500 ms)* |
| `ABORT` | `OK:ABORTED` *(immediately opens relay & clears fault)* |
| `CFG?` / `CFG <pulse> <wait>` | Reads or writes EEPROM default timings |

### Standalone PowerShell Test Utility
Run from `C:\Program Files\AstroSense Box\tools\` (works without N.I.N.A.):
```powershell
.\Test-TenMicronUsbReset.ps1 -Action All
.\Test-TenMicronUsbReset.ps1 -Action Status
.\Test-TenMicronUsbReset.ps1 -Action Weather
.\Test-TenMicronUsbReset.ps1 -Action Gps
.\Test-TenMicronUsbReset.ps1 -Action SyncWeather -MountIp 192.168.1.50
.\Test-TenMicronUsbReset.ps1 -Action SyncGps     -MountIp 192.168.1.50
.\Test-TenMicronUsbReset.ps1 -Action Abort
```

---

## 14. Troubleshooting & FAQ

| Symptom | Cause & Fix |
| :--- | :--- |
| **Arduino IDE fails upload with `butterfly_recv(pgm, &c, 1) failed`** | 1) Exit **AstroSense Box** (including the **System Tray icon**!) and close Serial Monitor / N.I.N.A. 2) Confirm Board = **`Arduino Leonardo`**. 3) Click **Upload**, and the instant it switches to `Uploading...`, **double-tap `RST` to `GND` twice within 0.5 s** (see Section 4.7). |
| **GPS shows `ERR:NO_GPS`** | 1) Make sure you flashed the latest Rev 1.2.1 firmware (starts at **38400 baud** for **BE-220** and auto-cycles `38400/9600/115200/4800`). 2) Confirm **BE-220 `TX` → Pro Micro `RXI` (Pin 0)** (not `TXO` Pin 1) and leave GPS `RX` unconnected. 3) Check that the BE-220's blue LED blinks 1×/sec (if no LEDs light, check `VCC`/`GND` pin order on the JST cable). |
| **GPS stays on `SEARCHING SATELLITES` (`FIX=0`)** | Point the ceramic patch antenna **UP** inside a **plastic** enclosure (metal blocks GPS) and place near a window or outdoors for 1–5 minutes for the initial cold start. |
| **Weather shows `ERR:BMP280_NO_HUMIDITY` or `ERR:NO_SENSOR`** | Many breakouts sold as "BME280" contain a **BMP280** (`0x58`, no humidity sensor) instead of a genuine BME280 (`0x60`). Also verify `SDA → Pin 2`, `SCL → Pin 3`, `VCC → +5 V`, `GND → GND`. |
| **Temperature reads a few degrees warm around sunset / early evening** | Print the enclosure in **Matte White or Matte Light Gray ASA/PETG** (avoid black/dark filaments) to reflect daytime or pre-sunset sunlight when a roll-off roof opens early, and mount the box away from warm computers (e.g., Eagle/mini-PC exhaust) or power supplies so the BME280 equilibrates quickly to true ambient air temperature. |
| **Pressure looks ~35–40 hPa lower than local weather apps** | Normal! AstroSense Box reports **local station pressure** at your elevation, which is what 10Micron's refraction model and ASCOM require (see Section 9). |
| **ASCOM Diagnostics freezes or fails opening Properties (`CO_E_SERVER_EXEC_FAILURE`)** | Close ASCOM Diagnostics and any running AstroSense tray icon, then re-run **`AstroSense-Box-Installer-v1.3.1.exe`** (ensure you have the latest `Preferred32Bit` build). |
| **Relay clicks ON immediately when plugging in USB** | Relay trigger jumper is on `LOW` instead of `HIGH`! **Unplug from mount immediately** and move the jumper to **`H` + `COM`**. |
| **10Micron front rocker switch stopped working** | Normal GM1000HPS V2 hardware behavior whenever a 3.5 mm plug is inserted in `EXT. SWITCH`. Use the Dashboard, N.I.N.A., or the optional Pin 4 pier button. |
| **Fast-blinking RX LED / `SAFETY FAULT`** | The 4.0-second hardware safety fuse tripped to protect the mount. Click **`ABORT / OPEN RELAY NOW`** (or hold the Pin 4 manual button for 3 s) to clear. |
| **Observatory PC / Eagle / Laptop drops USB mid-session** | Disable **USB Selective Suspend** on all USB ports used for AstroSense Box. On PrimaLuceLab **Eagle** computers, prefer an always-on **USB 3.0** port (rather than a software-switched USB 2.0 port) and mount AstroSense Box on the pier/lower rail away from the warm Eagle chassis. Rev 1.2.1 also automatically closes stale ports and retries read-only queries after brief USB glitches. |
| **Roof closes and GPS loses lock (`FIX=0`)** | Normal and completely safe! Weather, 10Micron refraction auto-sync, and relay control keep running uninterrupted; the Dashboard shows amber `SEARCHING SATELLITES` and blocks manual **Sync GPS Site** until a valid fix returns when the roof opens. |
| **Where are ASCOM diagnostic logs saved?** | `%USERPROFILE%\Documents\ASCOM\Logs YYYY-MM-DD\ASCOM.TenMicronReset.Switch.*.txt` |
