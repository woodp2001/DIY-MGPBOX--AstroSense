// ============================================================================
// AstroSense Box — 3D Printable Enclosure (10Micron GM1000HPS V2)
// Designed by Patrick Wood | Rev 1.2.1
//
// Fits off-the-shelf modules with zero supports required:
//   1. Pro Micro ATmega32U4 (5V / 16MHz, USB-C)  -> 33.5 x 18.5 mm bay (left-middle)
//   2. DC 5V 1-Channel Isolated Relay Module     -> 50.0 x 26.0 mm bay (right-rear)
//   3. 5V UART GPS (BE-220 / BN-220 / NEO-M8N / NEO-6M) -> 37.0 x 26.5 mm bay (rear-left, ceramic patch UP)
//   4. Bosch BME280 (5V I2C)                     -> Thermally isolated vented chamber (front-left)
//   5. 3.5mm TRS EXT. SWITCH pigtail             -> Right-wall cable slot + internal zip-tie anchor
//   6. Optional 12mm Pier Push-Button (Pin 4)    -> Front-right panel cutout (+ snap-in plug)
//   7. Optional 6x6x5mm Recessed Reset Switch    -> Left-wall 2.6mm paperclip pinhole + internal cradle (RST <-> GND)
//
// Print Settings:
//   - Material : PETG or ASA (recommended outdoors) or PLA
//   - Nozzle   : 0.4 mm | Layer Height: 0.20 mm | Perimeters: 4 | Infill: 20%
//   - Supports : NONE (print base bottom-down, lid top-down)
//   - Hardware : 4x M3 x 8mm (or M3 x 10mm) screws for lid
// ============================================================================

part = "all"; // Options: "base", "lid", "plug", "all"

// Outer Dimensions (mm)
box_w       = 112.0; // X width
box_d       = 94.0;  // Y depth
base_h      = 28.0;  // Z height of base
lid_t       = 2.6;   // Lid top thickness (2.0 mm solid behind 0.6 mm debossed logo = 100% GPS transparent)
logo_depth  = 0.6;   // 3 layers at 0.20 mm — prints flat face-down with ZERO supports!
button_dia  = 12.4;  // Round momentary switch hole diameter (update once switch is measured!)
wall        = 2.4;   // Perimeter wall thickness
floor_t     = 2.4;   // Floor thickness
lip_h       = 3.0;   // Lid inner alignment lip height
lip_clear   = 0.35;  // Printer clearance for smooth lid fit
corner_r    = 3.5;

// Mounting Flange (Rear: 35mm M6/1/4-20 dovetail centers + outer M5 slots) & Strap Tunnels
ear_w       = 14.0;
ear_t       = 4.0;
dovetail_cc = 35.0;  // Standard Losmandy/Vixen clamp spacing (35 mm M6 / 1/4"-20)
strap_w     = 18.0;  // Velcro / zip-tie strap tunnel width
strap_h     = 2.2;   // Strap tunnel internal passage height
strap_bar_t = 1.4;   // Flush bottom retainer bar thickness (sits flat at Z=0)
plinth_h    = 5.2;   // Raised interior floor plinth housing flush strap tunnels

// Fully-Enclosed Bottom-Open Rain & Radiation Snorkels over BME280 Vents (zero supports!)
shroud_d    = 7.6;   // Outward depth (5.6 mm air plenum + 2.0 mm solid outer shield wall)
shroud_gap  = 6.4;   // Bottom-only air intake height (Z=0..6.4 mm)

// M3 Corner Screw Bosses
boss_inset  = 6.2;
boss_od     = 7.6;
m3_pilot    = 2.8;   // Self-tapping M3 in PETG/PLA
m3_clear    = 3.4;

$fn = 36;

module rounded_box(w, d, h, r) {
    hull() {
        translate([r, r, 0])         cylinder(h=h, r=r);
        translate([w - r, r, 0])     cylinder(h=h, r=r);
        translate([r, d - r, 0])     cylinder(h=h, r=r);
        translate([w - r, d - r, 0]) cylinder(h=h, r=r);
    }
}

module base_enclosure() {
    difference() {
        union() {
            difference() {
                union() {
                    // Main outer shell
                    rounded_box(box_w, box_d, base_h, corner_r);

                    // Unobstructed Rear Dovetail / Pier Mounting Flange (35mm M6 centers + outer M5 slots)
                    translate([12.0, box_d - 2.0, 0])
                        cube([box_w - 24.0, ear_w + 2.0, ear_t]);

                    // Fully-Enclosed Bottom-Open Rain & Radiation Snorkel — FRONT BME280 Vents (X=9.5..36.5)
                    // Sealed on top, front, left & right; ambient air enters ONLY from the bottom (Z=0..6.4 mm)!
                    translate([9.5,  -shroud_d, 0])         cube([2.0, shroud_d, base_h]);            // Left cheek (to bed)
                    translate([34.5, -shroud_d, 0])         cube([2.0, shroud_d, base_h]);            // Right cheek (to bed)
                    translate([22.0, -shroud_d, 0])         cube([2.0, shroud_d, shroud_gap]);        // Center bridge fin
                    translate([9.5,  -shroud_d, shroud_gap]) cube([27.0, 2.0, base_h - shroud_gap]);  // Solid outer shield wall
                    translate([9.5,  -shroud_d, base_h - 2.4]) cube([27.0, shroud_d, 2.4]);           // Solid top roof cap

                    // Fully-Enclosed Bottom-Open Rain & Radiation Snorkel — LEFT BME280 Vents (Y=7.5..27.5)
                    translate([-shroud_d, 7.5,  0])         cube([shroud_d, 2.0, base_h]);            // Front cheek (to bed)
                    translate([-shroud_d, 25.5, 0])         cube([shroud_d, 2.0, base_h]);            // Rear cheek (to bed)
                    translate([-shroud_d, 16.5, 0])         cube([shroud_d, 2.0, shroud_gap]);        // Center bridge fin
                    translate([-shroud_d, 7.5,  shroud_gap]) cube([2.0, 20.0, base_h - shroud_gap]);  // Solid outer shield wall
                    translate([-shroud_d, 7.5,  base_h - 2.4]) cube([shroud_d, 20.0, 2.4]);           // Solid top roof cap
                }

                // Main interior cavity
                translate([wall, wall, floor_t])
                    cube([box_w - 2*wall, box_d - 2*wall, base_h]);

                // --- CUTOUTS ---
                // 1. Left Wall: USB-C Data Cable Cutout (15.0 x 10.2 mm — clears bulky shielded USB-C cable boots)
                translate([-1.0, 38.8, floor_t + 2.4])
                    cube([wall + 2.0, 15.0, 10.2]);

                // 1b. Left Wall: Recessed 2.6 mm Paperclip Reset Pinhole (RST <-> GND, for 6x6x5 mm tactile switch)
                translate([-0.5, 70.0, 10.5])
                    rotate([0, 90, 0])
                        cylinder(h=wall + 1.0, d=2.6);
                // Inner 4.4 mm plunger clearance counterbore (0.9 mm deep so 3.5 mm button cap moves freely)
                translate([wall - 0.9, 70.0, 10.5])
                    rotate([0, 90, 0])
                        cylinder(h=1.4, d=4.4);

                // 2. Right Wall: 3.5mm TRS Pigtail Strain-Relief Slot (aligned to Relay COM/NO)
                translate([box_w - wall - 1.0, 40.0, floor_t + 6.0])
                    cube([wall + 2.0, 6.5, 10.0]);

                // 3. Front Wall (Right): Round Momentary Pier Push-Button Cutout (Pin 4 <-> GND)
                // Raised to Z=15.5 mm so a 12 mm switch locknut clears both the 5.2 mm plinth and the lid lip cleanly
                translate([76.0, -1.0, 15.5])
                    rotate([-90, 0, 0])
                        cylinder(h=wall + 2.0, d=button_dia);

                // 4. BME280 Thermally Isolated Chamber Air Vents (Front wall + Left wall + Floor)
                // Front wall vent slots (X = 11..35)
                for (vx = [12, 17, 22, 27, 32]) {
                    translate([vx, -1.0, floor_t + 4.0])
                        cube([2.4, wall + 2.0, 14.0]);
                }
                // Left wall vent slots (Y = 10..26, clear of front-left M3 corner boss!)
                for (vy = [10.0, 14.5, 19.0, 23.5]) {
                    translate([-1.0, vy, floor_t + 4.0])
                        cube([wall + 2.0, 2.4, 14.0]);
                }
                // Bottom floor vent slots inside BME280 chamber
                for (vx = [12, 18, 24, 30]) {
                    translate([vx, 7.0, -1.0])
                        cube([2.4, 15.0, floor_t + 2.0]);
                }

                // 5. Rear Mounting Flange Holes:
                //    a) Standard 35mm Losmandy/Vixen Dovetail Clamp Bolt Holes (M6 / 1/4"-20, Ø6.6 mm)
                for (dx = [box_w/2 - dovetail_cc/2, box_w/2 + dovetail_cc/2]) {
                    translate([dx, box_d + ear_w/2, -1.0]) cylinder(h=ear_t + 2.0, d=6.6);
                }
                //    b) Outer M5 / #10 Pier Slots
                for (ex = [22.0, box_w - 22.0]) {
                    hull() {
                        translate([ex - 4.0, box_d + ear_w/2, -1.0]) cylinder(h=ear_t + 2.0, d=5.4);
                        translate([ex + 4.0, box_d + ear_w/2, -1.0]) cylinder(h=ear_t + 2.0, d=5.4);
                    }
                }
            }

            // Flush-Bottom Strap-Tunnel Plinth (Z = 0..5.2 mm under right/relay side; zero protrusion below Z=0!)
            translate([46.0, wall, 0])
                cube([box_w - wall - 46.0, box_d - 2*wall, plinth_h]);
        }

        // 6. Two Flush Underside Velcro / Zip-Tie Strap Tunnels (Y = 16..34 and Y = 62..80; 100% flat on bed!)
        for (sy = [16.0, 62.0]) {
            // Horizontal tunnel passage (Z = 1.4..3.6 mm)
            translate([48.0, sy, strap_bar_t])
                cube([56.0, strap_w, strap_h]);
            // Bottom entry/exit slots & center recess (leaves two flush 6 mm retainer bars at X=52..58 & X=94..100)
            translate([48.0,  sy, -0.5]) cube([4.0,  strap_w, strap_bar_t + 1.0]);
            translate([58.0,  sy, -0.5]) cube([36.0, strap_w, strap_bar_t + 1.0]);
            translate([100.0, sy, -0.5]) cube([4.0,  strap_w, strap_bar_t + 1.0]);
        }
    }

    // --- INTERNAL PARTITIONS, BAYS & STANDOFFS ---
    // A. BME280 Thermal Isolation Baffle Wall (leaves 0.3 mm Z clearance below lid seal rib so lid seats flush)
    // Separates front-left chamber X=2.4..38.0, Y=2.4..29.0
    difference() {
        union() {
            translate([wall, 29.0, floor_t])       cube([37.6, 2.2, base_h - floor_t - lip_h - 0.3]);
            translate([38.0, wall, floor_t])       cube([2.2, 28.8, base_h - floor_t - lip_h - 0.3]);
        }
        // Tiny 5x5 mm bottom cable pass-through notch for 4 I2C wires
        translate([22.0, 28.0, floor_t]) cube([6.0, 4.2, 4.5]);
    }
    // BME280 sensor shelf/rails inside vented chamber (holds 15.5 x 12 mm breakout elevated in airflow)
    translate([13.0, 10.0, floor_t]) cube([2.0, 14.0, 4.0]);
    translate([29.0, 10.0, floor_t]) cube([2.0, 14.0, 4.0]);

    // B. Pro Micro ATmega32U4 Cradle (19.0 mm inner bay Y=36.5..55.5 for 18.0-18.5 mm Pro Micro)
    // Wide 3.5 mm support rails (12.0 mm center channel -> >=3.0 mm shelf per side; 35.7 mm length fuses cleanly into X=38.5 end stop!)
    translate([wall + 0.5, 36.5, floor_t]) cube([35.7, 3.5, 4.0]); // Front support shelf
    translate([wall + 0.5, 52.0, floor_t]) cube([35.7, 3.5, 4.0]); // Rear support shelf
    translate([wall + 0.5, 34.7, floor_t]) cube([35.7, 1.8, 7.5]); // Front retainer (inner face Y=36.5)
    translate([wall + 0.5, 55.5, floor_t]) cube([35.7, 1.8, 7.5]); // Rear retainer  (inner face Y=55.5)
    translate([38.5, 34.7, floor_t])       cube([2.0, 22.6, 7.5]); // End stop

    // B2. Recessed 6x6x5 mm Tactile Reset Switch Cradle (Left Wall Y=70.0, Z=10.5 — clear of GPS bay X=11 & M3 boss Y=84)
    // Plunger points -X into the 2.6 mm paperclip pinhole; center backing rib supports switch body while leaving corner DIP legs clear!
    translate([wall, 65.2, floor_t]) cube([7.2, 9.6, 4.9]);  // Elevated pedestal (top Z=7.3 -> switch center Z=10.3..10.5)
    translate([wall, 65.2, 7.3])     cube([4.4, 1.6, 6.5]);  // Front cheek (stops at X=6.8 so RST/GND wires exit cleanly toward Pro Micro)
    translate([wall, 73.2, 7.3])     cube([7.2, 1.6, 6.5]);  // Rear cheek  (inner slot Y=66.8..73.2 = 6.4 mm for 6.0 mm switch)
    translate([8.0,  65.2, 7.3])     cube([1.6, 9.6, 6.5]);  // Solid outer backstop wall (X=8.0..9.6; 1.4 mm clear of GPS wall X=11)
    translate([6.9,  68.5, 7.3])     cube([1.2, 3.0, 6.5]);  // Center anti-flex stop rib behind switch body (clears 4 corner DIP pins!)

    // C. GPS Module Bay (Rear-Left: X = 11..49, Y = 63..90 — fits BN-220, NEO-6M, NEO-M8N!)
    // Ceramic patch antenna faces UP right beneath the thin 2.2 mm plastic lid
    translate([11.0, 61.5, floor_t]) cube([38.0, 2.0, 8.0]); // Front wall
    translate([49.0, 61.5, floor_t]) cube([2.0, 28.0, 8.0]); // Right wall (with wire gap at rear)
    translate([13.0, 65.0, floor_t]) cube([34.0, 2.0, 3.0]); // Support rail 1
    translate([13.0, 85.0, floor_t]) cube([34.0, 2.0, 3.0]); // Support rail 2

    // D. DC 5V 1-Channel Isolated Relay Module Bay (Right-Rear: X = 54..104, Y = 34.5..62.5)
    // Mounted strictly ON TOP of the Z=5.2 mm floor plinth so underside strap tunnels (Z=1.4..3.6) stay 100% clear!
    // Shifted 1.5 mm left for extra 5.6 mm wire bend clearance at the right-wall TRS screw terminals.
    translate([52.0, 32.5, plinth_h]) cube([53.0, 2.0, 6.5]); // Front retainer (Z=5.2..11.7)
    translate([52.0, 62.5, plinth_h]) cube([53.0, 2.0, 6.5]); // Rear retainer  (Z=5.2..11.7)
    translate([52.0, 32.5, plinth_h]) cube([2.0, 32.0, 6.5]); // Left stop      (Z=5.2..11.7)
    // 4 Standoff pads (3.2 mm tall ABOVE plinth -> Z=5.2..8.4 mm) for full underside solder-pin clearance
    for (rx = [56.5, 101.0]) {
        for (ry = [37.0, 58.0]) {
            translate([rx, ry, plinth_h]) cylinder(h=3.2, d=5.6);
        }
    }

    // E. Internal Cable Strain-Relief Zip-Tie Post (starts at Z=plinth_h so front strap tunnel stays 100% clear!)
    translate([96.0, 22.0, plinth_h]) cube([4.0, 8.0, 9.0]);

    // F. 4 Corner M3 Lid Screw Bosses
    for (bx = [boss_inset, box_w - boss_inset]) {
        for (by = [boss_inset, box_d - boss_inset]) {
            difference() {
                translate([bx, by, floor_t]) cylinder(h=base_h - floor_t, d=boss_od);
                translate([bx, by, floor_t + 6.0]) cylinder(h=base_h, d=m3_pilot);
            }
        }
    }
}

module lid_enclosure() {
    difference() {
        union() {
            // Outer flush top plate
            rounded_box(box_w, box_d, lid_t, corner_r);

            // Inner alignment perimeter lip (recessed around corner bosses)
            translate([wall + lip_clear, wall + lip_clear, lid_t])
                difference() {
                    cube([box_w - 2*(wall + lip_clear), box_d - 2*(wall + lip_clear), lip_h]);
                    translate([2.0, 2.0, -0.5])
                        cube([box_w - 2*(wall + lip_clear) - 4.0, box_d - 2*(wall + lip_clear) - 4.0, lip_h + 1.0]);
                    // Clearance notches for the 4 corner screw bosses
                    for (cx = [0, box_w - 2*(wall + lip_clear) - 10.0]) {
                        for (cy = [0, box_d - 2*(wall + lip_clear) - 10.0]) {
                            translate([cx - 1.0, cy - 1.0, -0.5]) cube([11.0, 11.0, lip_h + 1.0]);
                        }
                    }
                }

            // Thermal baffle seal rib (mirrored in X because lid prints face-down; mates with front-left BME280 wall!)
            translate([box_w - wall - 37.6, 29.0, lid_t]) cube([36.6, 2.2, lip_h]);
            translate([box_w - 40.2, wall + 1.0, lid_t])  cube([2.2, 27.8, lip_h]);
        }

        // 4 Corner M3 clearance holes
        for (bx = [boss_inset, box_w - boss_inset]) {
            for (by = [boss_inset, box_d - boss_inset]) {
                translate([bx, by, -0.5]) cylinder(h=lid_t + lip_h + 1.0, d=m3_clear);
            }
        }

        // Pro Micro RX Status LED viewing port (mirrored in X -> lands at X=11, Y=46 when lid is flipped onto base!)
        translate([box_w - 11.0, 46.0, -0.5]) cylinder(h=lid_t + 1.0, d=3.2);

        // Debossed Option 1 Logo (Star + Power Pulse + Sensor Arcs + Status Dot) + "ASTROSENSE BOX"
        // Mirrored in X because lid is modeled face-down at Z=0 for zero-support printing!
        translate([box_w / 2, 54.0, -0.05])
            mirror([1, 0, 0])
                linear_extrude(height=logo_depth + 0.05) {
                    // 4-point Polaris Star spikes
                    for (ang = [0, 90, 180, 270]) {
                        rotate([0, 0, ang])
                            polygon([[0, 22], [3.6, 8.8], [-3.6, 8.8]]);
                    }
                    // Central Power Ring (open at top) + Vertical Power Bar
                    difference() {
                        circle(r=6.8);
                        circle(r=4.2);
                        translate([-2.4, 2.2]) square([4.8, 6.0]);
                    }
                    translate([-1.25, 1.0]) square([2.5, 6.6]);
                    // Concentric Sensor Arcs
                    difference() {
                        circle(r=13.4);
                        circle(r=11.0);
                        for (ang = [0, 90, 180, 270])
                            rotate([0, 0, ang]) translate([-3.6, 6.0]) square([7.2, 12.0]);
                    }
                    difference() {
                        circle(r=17.8);
                        circle(r=15.8);
                        for (ang = [0, 90, 180, 270])
                            rotate([0, 0, ang]) translate([-4.4, 10.0]) square([8.8, 12.0]);
                        // Gap around emerald status dot at 45 deg
                        translate([11.8, 11.8]) circle(r=3.6);
                    }
                    // Status LED Dot (upper-right 45 deg)
                    translate([11.8, 11.8]) circle(r=2.3);
                }

        translate([box_w / 2, 17.5, -0.05])
            mirror([1, 0, 0])
                linear_extrude(height=logo_depth + 0.05)
                    text("ASTROSENSE BOX", size=6.6, font="Liberation Sans:style=Bold", halign="center", valign="center", spacing=1.08);
    }
}

module button_blanking_plug() {
    // Optional snap-in round plug if not installing the front momentary switch
    cylinder(h=1.8, d=button_dia + 3.2);
    translate([0, 0, 1.8]) cylinder(h=3.0, d=button_dia - 0.35);
}

if (part == "base") {
    base_enclosure();
} else if (part == "lid") {
    lid_enclosure();
} else if (part == "plug") {
    button_blanking_plug();
} else {
    base_enclosure();
    translate([0, box_d + 24, 0]) lid_enclosure();
    translate([box_w + 18, 18, 0]) button_blanking_plug();
}
