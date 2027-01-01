# AstroSense Box — 3D Printing & Assembly Guide
*Designed by Patrick Wood | Rev 1.2.1*

![AstroSense Box 3D Enclosure Preview](astrosense_enclosure_preview.png)

## 1. Included 3D Files (`enclosure/`)

| File | Dimensions (mm) | Solid Volume | Notes |
|---|---|---|---|
| `astrosense_box_base.stl` | `119.6 × 115.6 × 28.0` *(includes bottom-open rain snorkels + rear dovetail flange)* | `78.4 cm³` | Print flat bottom-down (**zero supports**) |
| `astrosense_box_lid.stl` | `112.0 × 94.0 × 5.6` *(2.6 mm top + 3.0 mm inner lip, 0.6 mm recessed Option 1 logo)* | `29.0 cm³` | Print flat **top face-down** (**zero supports**) |
| `astrosense_button_plug.stl` | `15.6 × 15.6 × 4.8` *(round snap-in plug)* | `0.7 cm³` | Optional snap-in blanking plug if not installing the round front pier switch |
| `astrosense_box_bambu_h2c.3mf` | All 3 parts arranged flat on one **Bambu Lab H2C** build plate | — | Ready to drag-and-drop into Bambu Studio / OrcaSlicer (`0.20 mm`, 4 walls, 20% gyroid, PETG/ASA, zero supports) |
| `astrosense_box.scad` | Parametric OpenSCAD source *(Rev 1.2.1)* | — | Edit `button_dia` or any clearance in seconds; all `.stl` and `.3mf` files above are freshly exported from Rev 1.2.1 |

All `.STL` files are verified **100% watertight 2-manifold** (`0` boundary edges, `0` non-manifold edges) and ready for **PrusaSlicer, Bambu Studio, OrcaSlicer, or Cura**.

---

## 2. Recommended Print Settings

- **Filament:** **Matte White or Matte Light Gray ASA** *(recommended)* or **PETG** *(best for UV durability, cold/dewy nights, and solar heat rejection; PLA works inside a fully shaded dome)*
  - *Thermal Accuracy Tip (Important):* Print the enclosure in **Matte White or Matte Light Gray** — avoid dark/black filaments if sunlight can ever reach the box (including roll-off roofs that open 1–2 hours before sunset). Dark enclosures absorb solar heat and radiate warmth into the BME280 chamber, causing artificially high temperature readings (`:SRTMP`) during early-evening imaging. A matte finish also minimizes stray-light glare near your OTA at night.
  - *GPS Tip:* **Avoid carbon-fiber (`ASA-CF` / `PETG-CF`) or metallic-filled filaments**, as conductive particles attenuate the 1.575 GHz GPS signal! Also avoid translucent white if you don't want internal LEDs glowing through the case at night.
- **Nozzle:** `0.4 mm`
- **Layer Height:** `0.20 mm`
- **Wall Loops / Perimeters:** `4` (gives solid, rigid `2.4 mm` walls)
- **Infill:** `20%` Gyroid or Grid
- **Supports:** **OFF (None required)** — all vent slots, cable ports, and button cutouts bridge cleanly across `≤ 15.0 mm`.
- **Orientation:**
  - `astrosense_box_base.stl`: Floor flat on build plate.
  - `astrosense_box_lid.stl`: Outer top face flat on build plate (inner alignment lip & thermal baffle rib pointing UP).
  - `astrosense_button_plug.stl`: Wide bezel flat on build plate.

---

## 3. Fasteners & Assembly Hardware

- **Pro Micro Wiring Note:** The Pro Micro cradle provides `4.0 mm` of clearance below the PCB (`Z = 2.4..6.4 mm`) — direct-solder wires (or use upward/right-angle headers) rather than downward pin headers + Dupont connectors.
- **Fasteners & Lid Screws:** `4 × M3 × 8 mm` (or `M3 × 10 mm`) button-head or socket-head screws — thread directly into the 4 corner self-tapping pilot holes.
- **Module Retention:** Drop-in cradles hold all 4 boards snugly; add a tiny dab of hot glue, silicone RTV, or double-sided foam tape under each module so nothing shifts in transit.
- **Cable Strain Relief:** Loop a small **zip-tie** around the internal right-side anchor post and the `3.5 mm TRS` pigtail jacket so pulling the cable never stresses the relay screw terminals.
- **Fully-Enclosed Bottom-Open Rain & Radiation Snorkels:** Completely solid top, outer wall, and side cheeks shield both the front and left BME280 vents from rain, wind-blown mist, dew, and direct solar/sky radiation — ambient air enters **only** through the `6.4 mm` bottom openings (and circulates out the bottom floor slots). Side cheeks and center divider fins rest flat on the build plate for **zero-support printing**.
- **Pier / Dovetail / Strap Mounting:**
  - **Rear Mounting Flange:** Standard **`35.0 mm` center-to-center `M6` / ¼"-20 bolt holes** (fits Losmandy/Vixen clamps) plus outer `M5` / `#10` pier slots — 100% clear of USB-C, 3.5 mm TRS, and BME280 vents.
  - **Underside Velcro / Zip-Tie Strap Tunnels:** Two built-in `18 mm` wide pass-through strap channels under the floor let you strap the box straight to a tripod leg or pier post with zero bolts.

---

## 4. Assembly Order (5 Minutes)

1. **Pre-wire & Bench-Test** everything outside the box first using the mandatory multimeter isolation checks in `USER_MANUAL.md`. Confirm the relay jumper is set to **`H` + `COM`** (`HIGH` trigger).
2. **Seat the BME280** into the **front-left vented chamber** on its two raised airflow rails, routing its 4 I2C wires cleanly through the small bottom notch in the thermal baffle wall.
   - *Why the baffle wall?* It seals the BME280 away from Pro Micro and relay coil self-heating so your 10Micron refraction temperature stays accurate!
3. **Seat the Pro Micro** into the **left-middle cradle** with its USB-C port aligned directly to the left-wall cutout.
4. **Seat the GPS Module** into the **rear-left sky-view bay** with its square **ceramic patch antenna facing UP** toward the thin `2.2 mm` lid.
5. **Seat the 5 V Isolated Relay Module** onto the **4 right-bay standoffs**, route the `3.5 mm TRS` pigtail out the right-wall slot, and zip-tie it to the internal strain-relief post. *(Verify the TRS Sleeve wire is insulated and disconnected!)*
6. **Front Button Port & Optional Recessed Reset Pinhole:**
   - Install an optional `12 mm` momentary pier push-button wired to `Pin 4 ↔ GND` — **or** snap in `astrosense_button_plug.stl` to seal the hole cleanly.
   - *(Optional Bench Reset Switch):* Drop a standard **`6 × 6 × 5 mm`** momentary tactile switch (wired `RST ↔ GND`) into the left-wall cradle behind the **`Ø 2.6 mm` paperclip pinhole** (`Y = 70 mm`, just behind the USB-C port) with a tiny dab of hot glue or RTV silicone — lets you double-tap the Pro Micro bootloader with a paperclip without removing the lid.
7. **Close the Lid:** Align the lid's inner lip and BME280 thermal rib onto the base (the `3.2 mm` LED viewing hole aligns directly above the Pro Micro's onboard `RX` status LED) and fasten with `4 × M3 × 8 mm` screws.
