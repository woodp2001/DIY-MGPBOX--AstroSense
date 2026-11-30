# Changelog

All notable changes to **AstroSense Box** are documented in this file.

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
