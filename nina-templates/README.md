# AstroSense Box — N.I.N.A. 3.x Advanced Sequencer Templates

Drop these ready-to-use JSON templates into your N.I.N.A. Advanced Sequencer Templates folder (usually `%LOCALAPPDATA%\NINA\Templates\` or `%USERPROFILE%\Documents\N.I.N.A\Templates\`, depending on **Options → Imaging → Sequence Template Folder**):

1. **`AstroSense_10Micron_Startup.json`** *(Start Area)*  
   Connects **AstroSense Box — 10Micron Switch** and **Weather (BME280)** → pulses Switch `0` (`Power Pulse`) to boot your 10Micron GM1000HPS V2 → waits `60 s` for Linux boot → connects the **10Micron ASCOM Telescope** → unparks scope.  
   *(Only use when the mount starts powered OFF!)*
2. **`AstroSense_10Micron_Shutdown.json`** *(End Area)*  
   Parks scope → waits `5 s` → disconnects Telescope → pulses Switch `0` (`Power Pulse`) for graceful Linux shutdown → waits `35 s` for red LED off.  
   *(Only use when the mount is powered ON — `EXT. SWITCH` is a momentary toggle, so pulsing an already-OFF mount will turn it back ON!)*
3. **`AstroSense_10Micron_SoftReboot.json`** *(Maintenance / Recovery)*  
   Parks scope → disconnects Telescope → triggers Switch `1` (`Soft Reboot Cycle`: 1.5 s off → 35 s wait → 1.5 s ON) → waits `95 s` → reconnects Telescope.

> **Important:** After importing a template into N.I.N.A. for the first time, verify the **Set Switch Value** instruction shows your connected **AstroSense Box** Switch channel (`0 = Power Pulse`, `1 = Soft Reboot Cycle`) and save the template once inside N.I.N.A.
