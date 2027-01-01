# Changelog

All notable changes to **AstroSense Box** are documented in this file.

## [1.3.1] — 2026-12-31
### Added
- **Tracking-Safe Refraction Auto-Sync (`:Gstat#` Guard — Enabled by Default):** Added a **"Skip auto-sync while mount is tracking (`:Gstat#` — safe for unguided subs)"** option in **Settings...** (`MountSkipSyncWhileTracking`, default `true`). Before sending `:SRTMP` / `:SRPRS`, background Auto-Sync queries `:Gstat#` on `TCP:3490` and defers cleanly whenever the mount is actively tracking (`0`, `9`, or `10`) so long unguided sub-exposures are never disturbed by mid-frame refraction steps — then pushes automatically when parked, stopped/idle, or slewing between targets. Manual **Push Weather Now** and explicit `SyncMountWeather` calls always push immediately.

## [1.3.0] — 2026-12-31
### Added
- **Live 10Micron Mount Power-State Detection (`TCP:3490`):** Non-intrusive `:GRTMP#` reachability probe (`TenMicronMountSync.ProbeMountOnline`) runs safely alongside N.I.N.A.'s 10Micron Telescope driver without blocking USB serial polling.
- **Idempotent Smart Power ON / Graceful OFF (Remote Observatory Safety):**
  - **ASCOM Switch 3 — `Mount Online (TCP:3490)` (Read-Only):** Reports live `True` (`ONLINE`) / `False` (`OFFLINE`) mount state to N.I.N.A. and ASCOM clients.
  - **ASCOM Switch 4 — `Mount Power (Smart ON/OFF)` (Read/Write):** Checks `TCP:3490` before pulsing — setting `ON` is a safe no-op if the mount is already `ONLINE` (pulses only if `OFFLINE`); setting `OFF` is a safe no-op if already `OFFLINE` (pulses only if `ONLINE`).
  - **Unconditional Recovery Preserved:** **Switch 0 (`Raw Power Pulse`)** and **Switch 1 (`Soft Reboot Cycle`)** always fire the physical `EXT. SWITCH` relay unconditionally — even if the mount is connected to N.I.N.A. or frozen on Ethernet.
  - Added ASCOM Actions `MountOnline`, `SmartPowerOn`, and `SmartPowerOff` (`DriverVersion` updated to `1.3`).
- **Live Monitor Dashboard Updates:** Added live `MOUNT: ONLINE (TCP:3490)` / `MOUNT: OFFLINE` status badge plus **`Smart ON`** and **`Smart OFF`** controls alongside **`Raw Pulse`**, **`Reboot Mount`**, and **`ABORT`**.
- **Idempotent N.I.N.A. 3.x Sequencer Templates:** Added `AstroSense_10Micron_SmartStartup.json` (`SwitchIndex = 4, Value = 1.0`) and `AstroSense_10Micron_SmartShutdown.json` (`SwitchIndex = 4, Value = 0.0`) so unattended remote sequences never invert mount power state.
- **3D Enclosure — Recessed `6 × 6 × 5 mm` Reset Switch Cradle:** Added an optional left-wall `Ø 2.6 mm` paperclip reset pinhole (`Y = 70 mm`, `Z = 10.5 mm`) with inner `Ø 4.4 mm` plunger clearance counterbore and drop-in `6 × 6 × 5 mm` tactile switch cradle (`RST ↔ GND`) with center anti-flex backstop rib (zero supports, 100% clear of GPS bay and corner boss), updated `V1_PARTS_LIST.csv` and `PRINT_GUIDE.md`, and re-exported `astrosense_box_base.stl` + `astrosense_box_bambu_h2c.3mf`.
- **Pro Micro Firmware `v1.2.2` — Hands-Free Remote 1200-Baud Auto-Reset Fix:** Detected Arduino AVR `CDC.cpp`'s bootloader magic key (`0x7777` at `0x0800` / `RAMEND-1`) in `loop()` so the firmware immediately forces the relay safely `OPEN` and stops petting `wdt_reset()`, allowing Arduino IDE's automatic 1200-baud software bootloader reset to complete cleanly in ~550 ms with **zero physical `RST ↔ GND` double-taps** (ideal for remote observatories!). Backward-compatible with existing `v1.2.1` Pro Micros as well.

## [1.2.1] — 2026-12-31
### Fixed
- **3D Enclosure (`enclosure/astrosense_box.scad` + Bambu Lab H2C `.3mf`):** Raised relay retainer walls, 4 relay standoffs (`3.2 mm` above the `5.2 mm` plinth → `Z = 5.2..8.4 mm`), and internal TRS zip-tie post onto `Z = plinth_h` so both underside Velcro/zip-tie strap tunnels (`Z = 1.4..3.6 mm`) are 100% unobstructed and relay underside solder pins clear the floor cleanly. Tightened Pro Micro cradle retainers to `19.0 mm` and widened both support rails to `3.5 mm` (`≥ 3.0 mm` solid shelf per side so an `18.0 mm` Pro Micro can never slip off), expanded the USB-C cutout to `15.0 × 10.2 mm` (`Z = 4.8..15.0 mm`) for bulky shielded cable boots, shifted relay bay `1.5 mm` left for extra TRS wire space, raised the front `12.4 mm` button hole `1.0 mm` (`Z = 15.5 mm`), added `0.3 mm` vertical seating clearance on the base BME280 thermal baffle wall, and exported fresh watertight STLs + ready-to-print `astrosense_box_bambu_h2c.3mf`.
- **Pro Micro Firmware (`TenMicronUsbReset.ino` v1.2.1):** Fixed NMEA degree/minute parsing directly from ASCII to eliminate 32-bit AVR float cancellation, synchronized RMC/GGA startup so `FIX=1` waits briefly for companion GGA altitude/satellite/HDOP data (with a 2.5 s fallback for RMC-only modules) while guarding against interleaved void talkers flickering `FIX=0`, entered BME280 Sleep mode (`0xF4 = 0x00`) prior to writing `config` (`0xF5`) per datasheet §5.4.6, added a `20 ms` conversion wait after BME280 hot-reconnect in `ENV?`, and discarded serial RX overflow bytes cleanly until `\n`.
- **ASCOM Local Server, Dashboard & Mount Sync:** Added **Exit AstroSense Box** to the System Tray menu and kept the tray icon/Auto-Sync alive when hiding the Dashboard while connected; added rate-limited automatic USB reconnection across `SharedHardware`, `Switch`, `ObservingConditions`, and `MonitorDashboardForm` (showing amber `RECONNECTING USB...` instead of stranding clients); blocked **Sync GPS Site** until `FIX=1` and added a confirmation dialog in the Dashboard; upgraded COM Auto-Detect to a zero-reset-safe two-pass scan (`DTR=false` first) with last-verified port caching; batched Setup Dialog `Query Status/Env/GPS` into a single serial session; released COM object counts deterministically in `Dispose()`; validated 10Micron mount ACK replies (`ack != '1'` raises a clear error); avoided `-000.0` / `-0000.0` formatting near zero; and aligned `DriverVersion` to `1.2`.
- **Universal Windows Portability (Any Windows 10/11 PC):** Added zero-dependency Standalone Windows Mode (`AscomCompat.cs` / `/define:STANDALONE_NO_ASCOM`) with per-user `HKCU` settings persistence, `Documents\AstroSenseBox\Logs` tracing, and `AutoScaleMode = None` for crisp High-DPI display scaling. `AstroSense-Box-Installer-v1.2.1.exe` now installs cleanly on any Windows PC (auto-selecting ASCOM Platform 7, ASCOM Platform 6, or Standalone Windows Mode), and `dist/AstroSense-Box-Monitor-Portable-v1.2.1.exe` runs immediately with zero installation, zero UAC/Admin prompt, and zero external dependencies.
- **CLI Tool, Installer & Docs:** Fixed `Test-TenMicronUsbReset.ps1 -Action SyncWeather` (`SENS=BME280` parsing + ACK check) and `-Action SyncGps` (locale-safe `InvariantCulture` parsing + `-0000.0` guard), passed `/quiet` to `/unregserver` in `Uninstall-AstroSense-Box.ps1`, added 32-bit `csc.exe` fallback to `Build-And-Register.ps1`, added toggle safety warning in `nina-templates/README.md`, re-rendered `pro_micro_wiring_diagram.jpg`, regenerated `AstroSense_Box_User_Manual.pdf`, and built both `dist/AstroSense-Box-Installer-v1.2.1.exe` and `dist/AstroSense-Box-Monitor-Portable-v1.2.1.exe`.

## [1.2.0] — 2026-11-29
### Added
- **AstroSense Box Rebrand & Custom Icon:** Custom 7-size transparent Windows `.ico` embedded across the Live Monitor GUI, System Tray, ASCOM Settings Dialog, and Standalone Windows Installer EXE.
- **Dark-Mode Observatory UI:** Matching dark observatory theme for both the Live Monitor Dashboard and the ASCOM Settings Dialog.
- **Live Telemetry Trend Graphs:** Rolling `2h / 4h / 6h` sparkline charts for Temperature, Dew Point Spread (with dew-warning threshold line), and Barometric Pressure (`hPa`) with trend deltas.
- **`°C / °F` Primary Unit Toggle:** One-click unit switching in the Live Monitor Dashboard.
- **Automatic GPS Baud-Rate Detection:** Firmware starts at `38400` baud for **Beitian BE-220 (u-blox M10)** modules and automatically cycles `38400 → 9600 → 115200 → 4800` for seamless compatibility with BN-220, NEO-M8N, and NEO-6M receivers.
- **Direct 10Micron Ethernet Sync (`TCP Port 3490`):** Periodic BME280 Temperature/Pressure refraction sync (`:SRTMP` / `:SRPRS`) and on-demand GPS site coordinate sync (`:St`, `:Sg`, `:Sev`).
- **3D-Printable Observatory Enclosure (v1.2):** Zero-support PETG/ASA base, lid (debossed Star + Power Pulse logo), and button plug STLs featuring fully-enclosed bottom-open rain/dew snorkels over the baffled BME280 chamber, `35.0 mm` dovetail/pier mounting flange, and dual `18 mm` Velcro/zip-tie strap tunnels.
- **N.I.N.A. 3.x Advanced Sequencer Templates:** Ready-to-import Startup, Graceful Shutdown, and Soft Reboot JSON templates.
- **Complete Step-by-Step User Manual (Markdown + Printable PDF):** Expanded `USER_MANUAL.md` & `AstroSense_Box_User_Manual.pdf` with full Arduino Pro Micro flashing & double-tap bootloader instructions, pinout table, local station vs. sea-level pressure guide, ASCOM Diagnostics walkthrough, and 10Micron GM1000HPS V2 mount checklist.
- **Standalone Windows Installer EXE:** Self-extracting `AstroSense-Box-Installer-v1.2.0.exe` supporting both ASCOM Platform 7 and Platform 6 without Visual Studio.

### Fixed
- **ASCOM Local Server COM Activation:** Fixed `IClassFactory` COM visibility/marshaling (`[ComVisible(true)]`, `[PreserveSig]` + `Marshal.QueryInterface`), added ASCOM Platform 7 DCOM `AppID` (`RunAs = Interactive User`, `AuthenticationLevel = 1`) and dual 64-bit/32-bit `CLSID` registration, switched build target to `anycpu32bitpreferred` (`<Prefer32Bit>true</Prefer32Bit>`) for sub-second cold DCOM startup from both 32-bit and 64-bit clients, and launched the post-install Dashboard non-elevated.
- **Dashboard Decimal Formatting:** Fixed `.ToString("0.1")` format strings to `.ToString("0.0")` in `MonitorDashboardForm.cs` for °F/°C Temperature, Pressure, Dew Point, Dew Spread, and GPS Altitude.
- **Arduino IDE Auto-Prototyping:** Placed custom `struct`/`enum` definitions above the first function in `TenMicronUsbReset.ino` for clean compilation in Arduino IDE 2.x.

## [1.1.0]
### Added
- Built-in zero-library Bosch BME280 I2C weather driver (with hardware I2C timeout and fake `0x58` BMP280 detection) and NMEA 0183 UART GPS parser (`BN-220` / `NEO-M8N`).
- Single-process ASCOM Local Server hosting both `ASCOM.TenMicronReset.Switch` and `ASCOM.TenMicronReset.ObservingConditions` on one shared USB-C COM port.

## [1.0.0]
### Added
- Initial ATmega32U4 USB CDC firmware (`PULSE`, `SOFTREBOOT`, `ABORT`, EEPROM timings, 4.0 s relay fuse, 2 s AVR watchdog) and ASCOM Switch Local Server for 10Micron GM1000HPS V2 `EXT. SWITCH`.
