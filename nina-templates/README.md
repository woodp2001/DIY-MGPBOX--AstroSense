# AstroSense Box — N.I.N.A. 3.x Advanced Sequencer Templates

Drop these ready-to-use JSON templates into your N.I.N.A. Advanced Sequencer Templates folder (usually `%LOCALAPPDATA%\NINA\Templates\` or `%USERPROFILE%\Documents\N.I.N.A\Templates\`, depending on **Options → Imaging → Sequence Template Folder**):

### Recommended for Remote Observatories (Idempotent Smart Power — Requires Mount IP in Settings)
1. **`AstroSense_10Micron_SmartStartup.json`** *(Start Area — Safe Idempotent Power ON)*  
   Connects **AstroSense Box — 10Micron Switch** and **Weather (BME280)** → sets Switch `4` (`Mount Power — Smart ON/OFF`) to `1.0` (checks `TCP:3490` first; boots only if OFFLINE, safe no-op if already ON!) → waits `60 s` → connects the **10Micron ASCOM Telescope** → unparks scope.
2. **`AstroSense_10Micron_SmartShutdown.json`** *(End Area — Safe Idempotent Graceful Power OFF)*  
   Parks scope → waits `5 s` → disconnects Telescope → sets Switch `4` (`Mount Power — Smart ON/OFF`) to `0.0` (checks `TCP:3490` first; shuts down only if ONLINE, safe no-op if already OFF!) → waits `35 s` for red LED off.

### Unconditional Recovery & Raw Toggle Templates (Works Even Without Mount IP or If Frozen)
3. **`AstroSense_10Micron_SoftReboot.json`** *(Maintenance / Recovery — Unconditional Cycle Boot)*  
   Parks scope → disconnects Telescope → triggers Switch `1` (`Soft Reboot Cycle`: 1.5 s off → 35 s wait → 1.5 s ON, always fires unconditionally even if Ethernet is frozen) → waits `95 s` → reconnects Telescope.
4. **`AstroSense_10Micron_Startup.json`** *(Raw Toggle Start Area)*  
   Pulses Switch `0` (`Raw Power Pulse`). *(Only use when the mount starts powered OFF and Mount IP is not configured!)*
5. **`AstroSense_10Micron_Shutdown.json`** *(Raw Toggle End Area)*  
   Parks, disconnects Telescope, and pulses Switch `0` (`Raw Power Pulse`). *(Only use when the mount is powered ON — `EXT. SWITCH` is a momentary toggle!)*

> **Important:** After importing a template into N.I.N.A. for the first time, verify the **Set Switch Value** instruction shows your connected **AstroSense Box** Switch channel (`0 = Raw Power Pulse`, `1 = Soft Reboot Cycle`, `4 = Mount Power Smart ON/OFF`) and save the template once inside N.I.N.A.
