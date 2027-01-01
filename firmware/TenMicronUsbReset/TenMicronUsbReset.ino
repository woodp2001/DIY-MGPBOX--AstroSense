/*
 * 10Micron GM1000HPS V2 USB Remote Switch, Reset Controller & Weather Sensor Firmware
 * Target MCU   : ATmega32U4 (Pro Micro 5V/16MHz USB-C, Arduino Micro, Leonardo, Custom PCB)
 *                Also compatible with Arduino Nano V3.0 (ATmega328P)
 * USB Interface: Native USB CDC Serial (115200 8N1, LF-terminated ASCII)
 *
 * Electrical Interfaces:
 *   1. 10Micron GM1000HPS V2 EXT. SWITCH (via galvanically isolated 5V relay):
 *      - Relay COM <-> 3.5mm TRS Tip
 *      - Relay NO  <-> 3.5mm TRS Ring
 *      - 3.5mm TRS Sleeve = UNCONNECTED (floating / isolated)
 *   2. Bosch BME280 Weather Sensor (I2C, 5V-compatible breakout, zero external libraries!):
 *      - Pro Micro Pin 2 (SDA) <-> BME280 SDA
 *      - Pro Micro Pin 3 (SCL) <-> BME280 SCL
 *      - Auto-detects I2C address 0x76 or 0x77; detects & flags fake BMP280 (chip ID 0x58)
 *      - I2C hardware bus timeout enabled so a bad sensor wire NEVER blocks relay control!
 *
 *   3. 5V TTL UART GPS Module (Beitian BE-220 / BN-220 / u-blox M10 / NEO-6M / NEO-M8N, auto-baud 38400/9600/115200/4800 8N1 NMEA):
 *      - GPS VCC <-> Pro Micro VCC (+5V)
 *      - GPS GND <-> Pro Micro GND
 *      - GPS TX  <-> Pro Micro RX (Pin 0, Hardware Serial1 RX — 3.3V TTL TX safe into 5V RX!)
 *      - GPS RX  = UNCONNECTED (receive-only; avoids 5V into 3.3V GPS RX pin)
 *      - Built-in checksummed NMEA 0183 parser ($GPRMC/$GNRMC + $GPGGA/$GNGGA), zero libraries!
 *
 * Serial Protocol (115200 8N1, commands terminated by '\n'):
 *   ID?                                         -> OK:10M-USB-RST,1.2.1
 *   STAT?                                       -> OK:STATE=<name>,RLY=<0|1>,REM=<ms>,ERR=<0|1>
 *   ENV?                                        -> OK:TEMP=<C>,PRES=<hPa>,HUM=<RH%>,DEWP=<C>,AGE=<ms>,SENS=BME280
 *   GPS?                                        -> OK:FIX=<0|1>,LAT=<deg>,LON=<deg>,ALT=<m>,SATS=<n>,HDOP=<v>,UTC=<iso>,AGE=<ms>
 *   PULSE [ms]                                  -> Momentary power ON/OFF toggle pulse (default 1500 ms)
 *   SOFTREBOOT [off_ms] [wait_ms] [on_ms]       -> Graceful off + 35s wait + boot pulse (1500/35000/1500)
 *   ABORT                                       -> Immediately open relay and return to IDLE
 *   CFG?                                        -> OK:CFG,<pulse>,<softwait>
 *   CFG <pulse> <softwait>                      -> Validate & persist defaults to EEPROM
 */

#include <Arduino.h>
#include <EEPROM.h>
#include <Wire.h>
#include <math.h>
#include <avr/wdt.h>

// ============================================================================
// Board Selection
// ============================================================================
// Enabled by default for 5V/16MHz Pro Micro (ATmega32U4, Type-C).
// Drives the Pro Micro's onboard RX LED (Pin 17, active-LOW) for status feedback.
// Comment this out if using the custom PCB or an Arduino Micro/Nano (uses D13).
#define BOARD_PRO_MICRO

// ============================================================================
// Firmware Metadata & Pin Mapping
// ============================================================================
static const char* DEVICE_ID      = "10M-USB-RST";
static const char* FW_VERSION     = "1.2.2";

// Relay driver pins (ATmega32U4: PB5=D9, PB6=D10; connect Relay IN to D10)
static const uint8_t PIN_RLY_ARM  = 9;
static const uint8_t PIN_RLY_TRIG = 10;

// Status / Sequence Active LED
#if defined(BOARD_PRO_MICRO) && defined(LED_BUILTIN_RX)
static const uint8_t PIN_LED_STAT       = LED_BUILTIN_RX; // Pro Micro onboard RX LED (Pin 17)
static const bool    LED_STAT_ACTIVE_HI = false;          // Pro Micro RX LED is active-LOW
#else
static const uint8_t PIN_LED_STAT       = 13;             // Arduino Micro/Nano/Custom PCB LED
static const bool    LED_STAT_ACTIVE_HI = true;
#endif

// Optional local manual push-button (Pin 4 = PD4; Pins 2 & 3 are reserved for I2C SDA/SCL!)
static const uint8_t PIN_BTN_MAN  = 4;

// ============================================================================
// Hard Safety Limits (milliseconds)
// ============================================================================
static const uint32_t MIN_PULSE_MS        = 500UL;
static const uint32_t MAX_PULSE_MS        = 3500UL;
static const uint32_t MIN_SOFTWAIT_MS     = 15000UL;
static const uint32_t MAX_SOFTWAIT_MS     = 90000UL;

// Absolute ceiling for continuous relay energization (4.0 s software safety fuse)
static const uint32_t MAX_RELAY_HOLD_MS   = 4000UL;

// Default Timings for 10Micron GM1000HPS V2 (1-3 s momentary pulse per manual)
static const uint32_t DEF_PULSE_MS        = 1500UL;
static const uint32_t DEF_SOFTWAIT_MS     = 35000UL;

// ============================================================================
// Built-In Zero-Library Bosch BME280 I2C Driver (0x76 / 0x77)
// (Custom types placed above first function for Arduino IDE auto-prototyping)
// ============================================================================
enum SensorState : uint8_t {
  SENS_NONE = 0,
  SENS_BME280,
  SENS_BMP280_NO_HUM
};

struct Config {
  uint32_t magic;
  uint32_t pulseMs;
  uint32_t softWaitMs;
  uint16_t checksum;
};

enum FsmState : uint8_t {
  ST_IDLE = 0,
  ST_PULSE,
  ST_SOFTREBOOT_OFF,
  ST_SOFTREBOOT_WAIT,
  ST_SOFTREBOOT_ON
};

static SensorState g_sensState    = SENS_NONE;
static uint8_t     g_bmeAddr      = 0x76;
static uint32_t    g_lastEnvMs    = 0;
static uint32_t    g_lastProbeMs  = 0;
static bool        g_envValid     = false;
static float       g_tempC        = 0.0f;
static float       g_pressHpa     = 0.0f;
static float       g_humPct       = 0.0f;
static float       g_dewPointC    = 0.0f;

// Bosch BME280 factory calibration parameters
static uint16_t dig_T1;
static int16_t  dig_T2, dig_T3;
static uint16_t dig_P1;
static int16_t  dig_P2, dig_P3, dig_P4, dig_P5, dig_P6, dig_P7, dig_P8, dig_P9;
static uint8_t  dig_H1, dig_H3;
static int16_t  dig_H2, dig_H4, dig_H5;
static int8_t   dig_H6;

static bool i2cWriteReg(uint8_t addr, uint8_t reg, uint8_t val) {
  Wire.beginTransmission(addr);
  Wire.write(reg);
  Wire.write(val);
  return (Wire.endTransmission() == 0);
}

static bool i2cReadBytes(uint8_t addr, uint8_t reg, uint8_t* buf, uint8_t len) {
  Wire.beginTransmission(addr);
  Wire.write(reg);
  if (Wire.endTransmission(false) != 0) return false;
  uint8_t got = Wire.requestFrom(addr, len);
  if (got != len) return false;
  for (uint8_t i = 0; i < len; ++i) {
    buf[i] = Wire.read();
  }
  return true;
}

static bool bmeReadCalibration(uint8_t addr) {
  uint8_t c1[24];
  uint8_t h1 = 0;
  uint8_t c2[7];

  if (!i2cReadBytes(addr, 0x88, c1, 24)) return false;
  if (!i2cReadBytes(addr, 0xA1, &h1, 1)) return false;
  if (!i2cReadBytes(addr, 0xE1, c2, 7))  return false;

  dig_T1 = (uint16_t)(c1[0]  | ((uint16_t)c1[1]  << 8));
  dig_T2 = (int16_t) (c1[2]  | ((uint16_t)c1[3]  << 8));
  dig_T3 = (int16_t) (c1[4]  | ((uint16_t)c1[5]  << 8));

  dig_P1 = (uint16_t)(c1[6]  | ((uint16_t)c1[7]  << 8));
  dig_P2 = (int16_t) (c1[8]  | ((uint16_t)c1[9]  << 8));
  dig_P3 = (int16_t) (c1[10] | ((uint16_t)c1[11] << 8));
  dig_P4 = (int16_t) (c1[12] | ((uint16_t)c1[13] << 8));
  dig_P5 = (int16_t) (c1[14] | ((uint16_t)c1[15] << 8));
  dig_P6 = (int16_t) (c1[16] | ((uint16_t)c1[17] << 8));
  dig_P7 = (int16_t) (c1[18] | ((uint16_t)c1[19] << 8));
  dig_P8 = (int16_t) (c1[20] | ((uint16_t)c1[21] << 8));
  dig_P9 = (int16_t) (c1[22] | ((uint16_t)c1[23] << 8));

  dig_H1 = h1;
  dig_H2 = (int16_t)(c2[0] | ((uint16_t)c2[1] << 8));
  dig_H3 = c2[2];
  // Sign-extend 12-bit signed values dig_H4 and dig_H5
  int16_t rawH4 = (int16_t)(((uint16_t)c2[3] << 4) | (c2[4] & 0x0F));
  if (rawH4 & 0x0800) rawH4 |= (int16_t)0xF000;
  dig_H4 = rawH4;
  int16_t rawH5 = (int16_t)(((uint16_t)c2[5] << 4) | ((c2[4] >> 4) & 0x0F));
  if (rawH5 & 0x0800) rawH5 |= (int16_t)0xF000;
  dig_H5 = rawH5;
  dig_H6 = (int8_t)c2[6];
  return true;
}

static bool bmeInit() {
  const uint8_t addrs[2] = { 0x76, 0x77 };
  g_sensState = SENS_NONE;
  g_envValid  = false;

  for (uint8_t i = 0; i < 2; ++i) {
    uint8_t chipId = 0;
    if (i2cReadBytes(addrs[i], 0xD0, &chipId, 1)) {
      if (chipId == 0x60) {
        g_bmeAddr = addrs[i];
        if (!bmeReadCalibration(g_bmeAddr)) continue;
        // Enter Sleep mode first per Bosch BME280 datasheet §5.4.6 so config (0xF5) is never ignored after MCU reset
        if (!i2cWriteReg(g_bmeAddr, 0xF4, 0x00)) continue; // sleep mode
        if (!i2cWriteReg(g_bmeAddr, 0xF2, 0x02)) continue; // ctrl_hum MUST be written before ctrl_meas
        if (!i2cWriteReg(g_bmeAddr, 0xF5, 0xA4)) continue; // 1000ms standby, filter coeff 2
        if (!i2cWriteReg(g_bmeAddr, 0xF4, 0x4B)) continue; // osrs_t=2x, osrs_p=2x, normal mode
        g_sensState = SENS_BME280;
        return true;
      } else if (chipId == 0x58) {
        g_bmeAddr   = addrs[i];
        g_sensState = SENS_BMP280_NO_HUM;
        return false;
      }
    }
  }
  return false;
}

static bool bmeSampleNow() {
  if (g_sensState != SENS_BME280) return false;
  uint8_t d[8];
  if (!i2cReadBytes(g_bmeAddr, 0xF7, d, 8)) {
    g_sensState = SENS_NONE;
    g_envValid  = false;
    return false;
  }

  int32_t adc_P = ((int32_t)d[0] << 12) | ((int32_t)d[1] << 4) | ((int32_t)d[2] >> 4);
  int32_t adc_T = ((int32_t)d[3] << 12) | ((int32_t)d[4] << 4) | ((int32_t)d[5] >> 4);
  int32_t adc_H = ((int32_t)d[6] << 8)  | (int32_t)d[7];

  if (adc_T == 0x80000L || adc_P == 0x80000L || adc_H == 0x8000L) {
    return false; // Sensor still completing first conversion
  }

  // Official Bosch BME280 floating-point compensation (Datasheet Section 8.1)
  float var1 = (((float)adc_T) / 16384.0f - ((float)dig_T1) / 1024.0f) * ((float)dig_T2);
  float var2 = ((((float)adc_T) / 131072.0f - ((float)dig_T1) / 8192.0f) *
                (((float)adc_T) / 131072.0f - ((float)dig_T1) / 8192.0f)) * ((float)dig_T3);
  int32_t t_fine = (int32_t)(var1 + var2);
  float tempC = (var1 + var2) / 5120.0f;

  // Pressure (Pa -> hPa)
  var1 = ((float)t_fine / 2.0f) - 64000.0f;
  var2 = var1 * var1 * ((float)dig_P6) / 32768.0f;
  var2 = var2 + var1 * ((float)dig_P5) * 2.0f;
  var2 = (var2 / 4.0f) + (((float)dig_P4) * 65536.0f);
  var1 = (((float)dig_P3) * var1 * var1 / 524288.0f + ((float)dig_P2) * var1) / 524288.0f;
  var1 = (1.0f + var1 / 32768.0f) * ((float)dig_P1);
  float pressHpa = 0.0f;
  if (var1 != 0.0f) {
    float p = 1048576.0f - (float)adc_P;
    p = (p - (var2 / 4096.0f)) * 6250.0f / var1;
    var1 = ((float)dig_P9) * p * p / 2147483648.0f;
    var2 = p * ((float)dig_P8) / 32768.0f;
    p = p + (var1 + var2 + ((float)dig_P7)) / 16.0f;
    pressHpa = p / 100.0f;
  }

  // Relative Humidity (%)
  float h = ((float)t_fine) - 76800.0f;
  h = ((float)adc_H - (((float)dig_H4) * 64.0f + ((float)dig_H5) / 16384.0f * h)) *
      (((float)dig_H2) / 65536.0f * (1.0f + ((float)dig_H6) / 67108864.0f * h *
      (1.0f + ((float)dig_H3) / 67108864.0f * h)));
  h = h * (1.0f - ((float)dig_H1) * h / 524288.0f);
  if (h > 100.0f) h = 100.0f;
  if (h < 0.0f)   h = 0.0f;

  // Dew Point (Magnus-Tetens formula, C)
  float rhSafe = (h < 0.1f) ? 0.1f : h;
  float gamma  = log(rhSafe / 100.0f) + (17.625f * tempC) / (243.04f + tempC);
  float dewC   = (243.04f * gamma) / (17.625f - gamma);

  g_tempC     = tempC;
  g_pressHpa  = pressHpa;
  g_humPct    = h;
  g_dewPointC = dewC;
  g_lastEnvMs = millis();
  g_envValid  = true;
  return true;
}

static void updateWeatherSensor() {
  const uint32_t now = millis();
  if (g_sensState != SENS_BME280) {
    // Re-probe every 10 seconds in case sensor is connected after boot
    if ((now - g_lastProbeMs) >= 10000UL) {
      g_lastProbeMs = now;
      if (bmeInit()) {
        bmeSampleNow();
      }
    }
    return;
  }

  // Sample every 2 seconds in background
  if (!g_envValid || (now - g_lastEnvMs) >= 2000UL) {
    bmeSampleNow();
  }
}

// ============================================================================
// Built-In Zero-Library NMEA 0183 GPS Parser (Hardware Serial1, Auto-Baud)
// Supports BE-220 (38400), BN-220/NEO-6M/M8N (9600), 115200, and 4800 baud
// Supports $GPRMC/$GNRMC (Lat/Lon/Date/Time/Status) & $GPGGA/$GNGGA (Alt/Sats/HDOP)
// ============================================================================
static const uint32_t GPS_BAUDS[] = { 38400UL, 9600UL, 115200UL, 4800UL };
static const uint8_t  GPS_BAUD_COUNT = sizeof(GPS_BAUDS) / sizeof(GPS_BAUDS[0]);
static uint8_t  g_gpsBaudIdx    = 0;
static uint32_t g_gpsBaudTryMs  = 0;
static uint32_t g_gpsLastNmeaMs = 0;

static bool     g_gpsSeenNmea = false;
static bool     g_gpsFix      = false;
static bool     g_gpsRmcFix   = false;
static bool     g_gpsGgaFix   = false;
static uint32_t g_gpsRmcFirstMs = 0;
static double   g_gpsLat      = 0.0;
static double   g_gpsLon      = 0.0;
static float    g_gpsAltM     = 0.0f;
static uint8_t  g_gpsSats     = 0;
static float    g_gpsHdop     = 99.99f;
static char     g_gpsUtc[24]  = "";
static uint32_t g_gpsFixMs    = 0;

static char     g_nmeaBuf[128];
static size_t   g_nmeaLen     = 0;

static uint8_t hexNibble(char c) {
  if (c >= '0' && c <= '9') return (uint8_t)(c - '0');
  if (c >= 'A' && c <= 'F') return (uint8_t)(c - 'A' + 10);
  if (c >= 'a' && c <= 'f') return (uint8_t)(c - 'a' + 10);
  return 0xFF;
}

static bool verifyNmeaChecksum(const char* s) {
  if (!s || s[0] != '$') return false;
  uint8_t cs = 0;
  size_t i = 1;
  while (s[i] && s[i] != '*') {
    cs ^= (uint8_t)s[i++];
  }
  if (s[i] != '*' || !s[i + 1] || !s[i + 2]) return false;
  uint8_t hi = hexNibble(s[i + 1]);
  uint8_t lo = hexNibble(s[i + 2]);
  if (hi == 0xFF || lo == 0xFF) return false;
  return cs == (uint8_t)((hi << 4) | lo);
}

static bool parseNmeaCoord(const char* dm, char hemi, double& outDeg) {
  if (!dm || dm[0] == '\0') return false;
  // Split integer degrees (dd or ddd) and fractional minutes (mm.mmmm) directly
  // from ASCII to avoid 32-bit AVR float cancellation in (raw - deg * 100.0).
  const char* dot = strchr(dm, '.');
  size_t intLen = dot ? (size_t)(dot - dm) : strlen(dm);
  if (intLen < 3 || intLen > 5) return false;
  size_t degLen = intLen - 2;
  int deg = 0;
  for (size_t i = 0; i < degLen; ++i) {
    if (dm[i] < '0' || dm[i] > '9') return false;
    deg = deg * 10 + (dm[i] - '0');
  }
  double mins = strtod(dm + degLen, nullptr);
  if (mins < 0.0 || mins >= 60.0) return false;
  double val = (double)deg + (mins / 60.0);
  if (hemi == 'S' || hemi == 'W') val = -val;
  else if (hemi != 'N' && hemi != 'E') return false;
  outDeg = val;
  return true;
}

static void parseNmeaSentence(char* sentence) {
  if (!verifyNmeaChecksum(sentence)) return;
  g_gpsSeenNmea   = true;
  g_gpsLastNmeaMs = millis();

  // Strip checksum tail
  char* star = strchr(sentence, '*');
  if (star) *star = '\0';

  // Split comma-separated fields (preserving empty fields!)
  char* f[16];
  uint8_t nf = 0;
  char* p = sentence;
  while (nf < 16) {
    f[nf++] = p;
    char* comma = strchr(p, ',');
    if (!comma) break;
    *comma = '\0';
    p = comma + 1;
  }
  if (nf < 6 || strlen(f[0]) < 6) return;

  const char* msgType = f[0] + 3; // Skip "$GP" / "$GN" / "$GL" / "$GA"

  // ---- RMC: $xxRMC,hhmmss.ss,A,lat,N,lon,W,spd,cog,ddmmyy,... ----
  if (strcmp(msgType, "RMC") == 0 && nf >= 10) {
    bool valid = (f[2][0] == 'A');
    if (valid) {
      double lat, lon;
      if (parseNmeaCoord(f[3], f[4][0], lat) && parseNmeaCoord(f[5], f[6][0], lon)) {
        const uint32_t now = millis();
        if (!g_gpsRmcFix) g_gpsRmcFirstMs = now;
        g_gpsRmcFix = true;
        g_gpsLat    = lat;
        g_gpsLon    = lon;
        // Wait briefly for companion GGA sentence so ALT/SATS/HDOP are populated before reporting FIX=1,
        // while still falling back gracefully after 2.5s if a receiver outputs RMC only.
        if (g_gpsGgaFix || (now - g_gpsRmcFirstMs) >= 2500UL) {
          g_gpsFix   = true;
          g_gpsFixMs = now;
        }
      }
      // Format ISO-8601 UTC: YYYY-MM-DDTHH:MM:SSZ
      if (strlen(f[1]) >= 6 && strlen(f[9]) >= 6) {
        snprintf(g_gpsUtc, sizeof(g_gpsUtc), "20%c%c-%c%c-%c%cT%c%c:%c%c:%c%cZ",
                 f[9][4], f[9][5], f[9][2], f[9][3], f[9][0], f[9][1],
                 f[1][0], f[1][1], f[1][2], f[1][3], f[1][4], f[1][5]);
      }
    } else {
      // Avoid flickering FIX=0 if an interleaved secondary talker emits a void sentence during a valid 3D fix
      if (!g_gpsFix || (millis() - g_gpsFixMs) >= 2500UL) {
        g_gpsRmcFix = false;
        g_gpsGgaFix = false;
        g_gpsFix    = false;
      }
    }
  }
  // ---- GGA: $xxGGA,hhmmss,lat,N,lon,W,qual,sats,hdop,alt,M,... ----
  else if (strcmp(msgType, "GGA") == 0 && nf >= 10) {
    uint8_t qual = (uint8_t)atoi(f[6]);
    g_gpsSats = (uint8_t)atoi(f[7]);
    if (f[8][0] != '\0') g_gpsHdop = (float)atof(f[8]);
    if (qual > 0) {
      double lat, lon;
      if (parseNmeaCoord(f[2], f[3][0], lat) && parseNmeaCoord(f[4], f[5][0], lon)) {
        g_gpsLat    = lat;
        g_gpsLon    = lon;
        g_gpsGgaFix = true;
        g_gpsFix    = true;
        g_gpsFixMs  = millis();
      }
      if (f[9][0] != '\0') g_gpsAltM = (float)atof(f[9]);
    } else {
      if (!g_gpsFix || (millis() - g_gpsFixMs) >= 2500UL) {
        g_gpsGgaFix = false;
        g_gpsFix    = false;
      }
    }
  }
}

static void pollGps() {
#if defined(HAVE_HWSERIAL1) || defined(USBCON)
  while (Serial1.available() > 0) {
    char c = (char)Serial1.read();
    if (c == '$') {
      g_nmeaLen = 0;
      g_nmeaBuf[g_nmeaLen++] = c;
    } else if (c == '\n') {
      if (g_nmeaLen > 6) {
        g_nmeaBuf[g_nmeaLen] = '\0';
        parseNmeaSentence(g_nmeaBuf);
      }
      g_nmeaLen = 0;
    } else if (c != '\r' && g_nmeaLen > 0) {
      if (g_nmeaLen < sizeof(g_nmeaBuf) - 1) {
        g_nmeaBuf[g_nmeaLen++] = c;
      } else {
        g_nmeaLen = 0;
      }
    }
  }
  const uint32_t now = millis();
  // Mark fix stale if no valid sentence for > 15 seconds
  if (g_gpsFix && (now - g_gpsFixMs) > 15000UL) {
    g_gpsFix    = false;
    g_gpsRmcFix = false;
    g_gpsGgaFix = false;
  }
  // If NMEA stream stops for > 10 seconds, resume auto-baud scanning
  if (g_gpsSeenNmea && (now - g_gpsLastNmeaMs) > 10000UL) {
    g_gpsSeenNmea  = false;
    g_gpsBaudTryMs = now;
  }
  // Auto-cycle Serial1 baud rate every 2.5s until a valid NMEA checksum is seen
  if (!g_gpsSeenNmea && (now - g_gpsBaudTryMs) >= 2500UL) {
    g_gpsBaudIdx   = (uint8_t)((g_gpsBaudIdx + 1) % GPS_BAUD_COUNT);
    g_gpsBaudTryMs = now;
    g_nmeaLen      = 0;
    Serial1.end();
    Serial1.begin(GPS_BAUDS[g_gpsBaudIdx]);
  }
#endif
}

// ============================================================================
// Persistent EEPROM Configuration (struct Config defined at top of sketch)
// ============================================================================
static const uint32_t EEPROM_MAGIC = 0x31304D53UL; // "10MS"

static Config g_cfg;

static uint16_t calcChecksum(const Config& c) {
  const uint8_t* p = reinterpret_cast<const uint8_t*>(&c);
  uint16_t sum = 0xA55A;
  for (size_t i = 0; i < offsetof(Config, checksum); ++i) {
    sum = (uint16_t)((sum << 5) + sum + p[i]);
  }
  return sum;
}

static bool isConfigValid(const Config& c) {
  return (c.magic == EEPROM_MAGIC) &&
         (c.checksum == calcChecksum(c)) &&
         (c.pulseMs >= MIN_PULSE_MS && c.pulseMs <= MAX_PULSE_MS) &&
         (c.softWaitMs >= MIN_SOFTWAIT_MS && c.softWaitMs <= MAX_SOFTWAIT_MS);
}

static void loadDefaultConfig() {
  g_cfg.magic      = EEPROM_MAGIC;
  g_cfg.pulseMs    = DEF_PULSE_MS;
  g_cfg.softWaitMs = DEF_SOFTWAIT_MS;
  g_cfg.checksum   = calcChecksum(g_cfg);
}

static void loadConfig() {
  Config stored;
  EEPROM.get(0, stored);
  if (isConfigValid(stored)) {
    g_cfg = stored;
  } else {
    loadDefaultConfig();
    EEPROM.put(0, g_cfg);
  }
}

static void saveConfig() {
  g_cfg.magic    = EEPROM_MAGIC;
  g_cfg.checksum = calcChecksum(g_cfg);
  EEPROM.put(0, g_cfg);
}

// ============================================================================
// Relay Interlock Driver (Fail-Safe)
// ============================================================================
static bool     g_relayClosed    = false;
static uint32_t g_relayClosedAt  = 0;
static bool     g_safetyFault    = false;

static void setRelay(bool closeContact) {
  if (closeContact) {
    if (!g_relayClosed) {
      g_relayClosedAt = millis();
    }
    digitalWrite(PIN_RLY_ARM, HIGH);
    digitalWrite(PIN_RLY_TRIG, HIGH);
    g_relayClosed = true;
  } else {
    digitalWrite(PIN_RLY_TRIG, LOW);
    digitalWrite(PIN_RLY_ARM, LOW);
    g_relayClosed = false;
  }
}

// ============================================================================
// Autonomous Sequence Finite State Machine (enum FsmState defined at top)
// ============================================================================
static FsmState g_state         = ST_IDLE;
static uint32_t g_phaseStartMs  = 0;
static uint32_t g_phaseDurMs    = 0;
static uint32_t g_seqWaitMs     = 0;
static uint32_t g_seqOnMs       = 0;

static const char* stateName(FsmState st) {
  switch (st) {
    case ST_IDLE:            return "IDLE";
    case ST_PULSE:           return "PULSE";
    case ST_SOFTREBOOT_OFF:  return "SOFTREBOOT_OFF";
    case ST_SOFTREBOOT_WAIT: return "SOFTREBOOT_WAIT";
    case ST_SOFTREBOOT_ON:   return "SOFTREBOOT_ON";
    default:                 return "UNKNOWN";
  }
}

static void enterState(FsmState nextState, bool relayOn, uint32_t durationMs) {
  g_state        = nextState;
  g_phaseStartMs = millis();
  g_phaseDurMs   = durationMs;
  setRelay(relayOn);
}

static void abortSequence() {
  setRelay(false);
  g_state       = ST_IDLE;
  g_phaseDurMs  = 0;
  g_seqWaitMs   = 0;
  g_seqOnMs     = 0;
}

static uint32_t remainingTotalMs() {
  if (g_state == ST_IDLE) return 0;
  uint32_t elapsed = millis() - g_phaseStartMs;
  uint32_t remPhase = (elapsed < g_phaseDurMs) ? (g_phaseDurMs - elapsed) : 0;

  switch (g_state) {
    case ST_SOFTREBOOT_OFF:
      return remPhase + g_seqWaitMs + g_seqOnMs;
    case ST_SOFTREBOOT_WAIT:
      return remPhase + g_seqOnMs;
    default:
      return remPhase;
  }
}

static void updateFsm() {
  const uint32_t now = millis();

  if (g_relayClosed && (now - g_relayClosedAt) > MAX_RELAY_HOLD_MS) {
    abortSequence();
    g_safetyFault = true;
    return;
  }

  if (g_state == ST_IDLE) {
    if (g_relayClosed) setRelay(false);
    return;
  }

  if ((now - g_phaseStartMs) < g_phaseDurMs) {
    return;
  }

  switch (g_state) {
    case ST_PULSE:
    case ST_SOFTREBOOT_ON:
      abortSequence();
      break;

    case ST_SOFTREBOOT_OFF:
      enterState(ST_SOFTREBOOT_WAIT, false, g_seqWaitMs);
      break;

    case ST_SOFTREBOOT_WAIT:
      enterState(ST_SOFTREBOOT_ON, true, g_seqOnMs);
      break;

    default:
      abortSequence();
      break;
  }
}

// ============================================================================
// Status LED & Local Manual Button
// ============================================================================
static void writeStatusLed(bool on) {
  digitalWrite(PIN_LED_STAT, (on == LED_STAT_ACTIVE_HI) ? HIGH : LOW);
}

static void updateStatusLed() {
  const uint32_t now = millis();
  if (g_safetyFault) {
    writeStatusLed(((now / 100UL) & 1UL) != 0);
  } else if (g_state == ST_IDLE) {
    writeStatusLed((now % 2000UL) < 100UL);
  } else if (g_relayClosed) {
    writeStatusLed(true);
  } else {
    writeStatusLed(((now / 400UL) & 1UL) != 0);
  }
}

static bool     g_btnLastRaw      = HIGH;
static bool     g_btnStable       = HIGH;
static uint32_t g_btnDebounceMs   = 0;
static uint32_t g_btnPressedAtMs  = 0;
static bool     g_btnLongHandled  = false;

static void updateManualButton() {
  const uint32_t now = millis();
  const bool raw = digitalRead(PIN_BTN_MAN);

  if (raw != g_btnLastRaw) {
    g_btnDebounceMs = now;
    g_btnLastRaw = raw;
  }

  if ((now - g_btnDebounceMs) >= 40UL && raw != g_btnStable) {
    g_btnStable = raw;
    if (g_btnStable == LOW) {
      g_btnPressedAtMs = now;
      g_btnLongHandled = false;
    } else {
      uint32_t held = now - g_btnPressedAtMs;
      if (!g_btnLongHandled && held >= 50UL && held < 2000UL) {
        if (g_state == ST_IDLE) {
          g_safetyFault = false;
          enterState(ST_PULSE, true, g_cfg.pulseMs);
        } else {
          abortSequence();
        }
      }
    }
  }

  if (g_btnStable == LOW && !g_btnLongHandled && (now - g_btnPressedAtMs) >= 3000UL) {
    g_btnLongHandled = true;
    abortSequence();
    g_safetyFault = false;
  }
}

// ============================================================================
// Serial Command Parser
// ============================================================================
static char   g_rxBuf[96];
static size_t g_rxLen      = 0;
static bool   g_rxOverflow = false;

static bool parseUint32Token(const char* tok, uint32_t& outVal) {
  if (!tok || *tok == '\0') return false;
  char* endPtr = nullptr;
  unsigned long val = strtoul(tok, &endPtr, 10);
  if (endPtr == tok || *endPtr != '\0') return false;
  outVal = (uint32_t)val;
  return true;
}

static void handleCommand(char* line) {
  while (*line == ' ' || *line == '\t') ++line;
  size_t len = strlen(line);
  while (len > 0 && (line[len - 1] == ' ' || line[len - 1] == '\t' || line[len - 1] == '\r')) {
    line[--len] = '\0';
  }
  if (len == 0) return;

  char* argv[5] = { nullptr, nullptr, nullptr, nullptr, nullptr };
  uint8_t argc = 0;
  char* p = line;
  while (*p && argc < 5) {
    while (*p == ' ' || *p == '\t') ++p;
    if (!*p) break;
    argv[argc++] = p;
    while (*p && *p != ' ' && *p != '\t') ++p;
    if (*p) *p++ = '\0';
  }

  for (char* c = argv[0]; *c; ++c) {
    if (*c >= 'a' && *c <= 'z') *c = (char)(*c - 'a' + 'A');
  }

  // ---- ID? ----
  if (strcmp(argv[0], "ID?") == 0) {
    Serial.print(F("OK:"));
    Serial.print(DEVICE_ID);
    Serial.print(',');
    Serial.println(FW_VERSION);
    return;
  }

  // ---- STAT? ----
  if (strcmp(argv[0], "STAT?") == 0) {
    Serial.print(F("OK:STATE="));
    Serial.print(stateName(g_state));
    Serial.print(F(",RLY="));
    Serial.print(g_relayClosed ? '1' : '0');
    Serial.print(F(",REM="));
    Serial.print(remainingTotalMs());
    Serial.print(F(",ERR="));
    Serial.println(g_safetyFault ? '1' : '0');
    return;
  }

  // ---- ENV? (Bosch BME280 Temperature, Pressure, Humidity, DewPoint) ----
  if (strcmp(argv[0], "ENV?") == 0) {
    if (g_sensState == SENS_NONE) {
      if (bmeInit()) {
        wdt_reset();
        delay(20); // Allow first 2x oversampled conversion to complete after hot-reconnect
      }
    }
    if (g_sensState == SENS_BMP280_NO_HUM) {
      Serial.println(F("ERR:BMP280_NO_HUMIDITY"));
      return;
    }
    if (g_sensState != SENS_BME280) {
      Serial.println(F("ERR:NO_SENSOR"));
      return;
    }
    if (!g_envValid) {
      bmeSampleNow();
    }
    if (!g_envValid) {
      Serial.println(F("ERR:SENSOR_NOT_READY"));
      return;
    }
    Serial.print(F("OK:TEMP="));
    Serial.print(g_tempC, 2);
    Serial.print(F(",PRES="));
    Serial.print(g_pressHpa, 2);
    Serial.print(F(",HUM="));
    Serial.print(g_humPct, 2);
    Serial.print(F(",DEWP="));
    Serial.print(g_dewPointC, 2);
    Serial.print(F(",AGE="));
    Serial.print(millis() - g_lastEnvMs);
    Serial.println(F(",SENS=BME280"));
    return;
  }

  // ---- GPS? (NMEA 0183 Lat, Lon, Alt, Sats, HDOP, UTC) ----
  if (strcmp(argv[0], "GPS?") == 0) {
    if (!g_gpsSeenNmea) {
      Serial.println(F("ERR:NO_GPS"));
      return;
    }
    Serial.print(F("OK:FIX="));
    Serial.print(g_gpsFix ? '1' : '0');
    Serial.print(F(",LAT="));
    Serial.print(g_gpsLat, 6);
    Serial.print(F(",LON="));
    Serial.print(g_gpsLon, 6);
    Serial.print(F(",ALT="));
    Serial.print(g_gpsAltM, 1);
    Serial.print(F(",SATS="));
    Serial.print(g_gpsSats);
    Serial.print(F(",HDOP="));
    Serial.print(g_gpsHdop, 2);
    Serial.print(F(",UTC="));
    Serial.print(g_gpsUtc);
    Serial.print(F(",AGE="));
    Serial.println(g_gpsFix ? (millis() - g_gpsFixMs) : 0UL);
    return;
  }

  // ---- ABORT ----
  if (strcmp(argv[0], "ABORT") == 0) {
    abortSequence();
    g_safetyFault = false;
    Serial.println(F("OK:ABORTED"));
    return;
  }

  // ---- CFG? ----
  if (strcmp(argv[0], "CFG?") == 0) {
    Serial.print(F("OK:CFG,"));
    Serial.print(g_cfg.pulseMs);
    Serial.print(',');
    Serial.println(g_cfg.softWaitMs);
    return;
  }

  // ---- CFG <pulse> <softwait> ----
  if (strcmp(argv[0], "CFG") == 0) {
    if (argc != 3) { Serial.println(F("ERR:ARGS")); return; }
    uint32_t pMs, swMs;
    if (!parseUint32Token(argv[1], pMs) ||
        !parseUint32Token(argv[2], swMs)) {
      Serial.println(F("ERR:PARSE"));
      return;
    }
    if (pMs  < MIN_PULSE_MS    || pMs  > MAX_PULSE_MS    ||
        swMs < MIN_SOFTWAIT_MS || swMs > MAX_SOFTWAIT_MS) {
      Serial.println(F("ERR:RANGE"));
      return;
    }
    g_cfg.pulseMs    = pMs;
    g_cfg.softWaitMs = swMs;
    saveConfig();
    Serial.println(F("OK:CFG_SAVED"));
    return;
  }

  if (g_state != ST_IDLE) {
    Serial.println(F("ERR:BUSY"));
    return;
  }

  // ---- PULSE [ms] ----
  if (strcmp(argv[0], "PULSE") == 0) {
    uint32_t ms = g_cfg.pulseMs;
    if (argc >= 2) {
      if (!parseUint32Token(argv[1], ms) || ms < MIN_PULSE_MS || ms > MAX_PULSE_MS) {
        Serial.println(F("ERR:RANGE"));
        return;
      }
    }
    g_safetyFault = false;
    enterState(ST_PULSE, true, ms);
    Serial.println(F("OK:PULSE"));
    return;
  }

  // ---- SOFTREBOOT [off_ms] [wait_ms] [on_ms] ----
  if (strcmp(argv[0], "SOFTREBOOT") == 0) {
    uint32_t offMs  = g_cfg.pulseMs;
    uint32_t waitMs = g_cfg.softWaitMs;
    uint32_t onMs   = g_cfg.pulseMs;
    if (argc >= 2 && !parseUint32Token(argv[1], offMs))  { Serial.println(F("ERR:PARSE")); return; }
    if (argc >= 3 && !parseUint32Token(argv[2], waitMs)) { Serial.println(F("ERR:PARSE")); return; }
    if (argc >= 4 && !parseUint32Token(argv[3], onMs))   { Serial.println(F("ERR:PARSE")); return; }
    if (offMs  < MIN_PULSE_MS    || offMs  > MAX_PULSE_MS    ||
        waitMs < MIN_SOFTWAIT_MS || waitMs > MAX_SOFTWAIT_MS ||
        onMs   < MIN_PULSE_MS    || onMs   > MAX_PULSE_MS) {
      Serial.println(F("ERR:RANGE"));
      return;
    }
    g_safetyFault = false;
    g_seqWaitMs   = waitMs;
    g_seqOnMs     = onMs;
    enterState(ST_SOFTREBOOT_OFF, true, offMs);
    Serial.println(F("OK:SOFTREBOOT"));
    return;
  }

  Serial.println(F("ERR:UNKNOWN_CMD"));
}

static void pollSerial() {
  while (Serial.available() > 0) {
    char c = (char)Serial.read();
    if (c == '\n') {
      if (!g_rxOverflow) {
        g_rxBuf[g_rxLen] = '\0';
        handleCommand(g_rxBuf);
      }
      g_rxLen      = 0;
      g_rxOverflow = false;
    } else if (c != '\r' && !g_rxOverflow) {
      if (g_rxLen < sizeof(g_rxBuf) - 1) {
        g_rxBuf[g_rxLen++] = c;
      } else {
        g_rxLen      = 0;
        g_rxOverflow = true;
        Serial.println(F("ERR:OVERFLOW"));
      }
    }
  }
}

// ============================================================================
// Setup & Main Loop
// ============================================================================
void setup() {
  MCUSR = 0;
  wdt_disable();

  // Immediately lock both relay interlock pins LOW before configuring anything else
  digitalWrite(PIN_RLY_ARM, LOW);
  digitalWrite(PIN_RLY_TRIG, LOW);
  pinMode(PIN_RLY_ARM, OUTPUT);
  pinMode(PIN_RLY_TRIG, OUTPUT);
  digitalWrite(PIN_RLY_ARM, LOW);
  digitalWrite(PIN_RLY_TRIG, LOW);

  pinMode(PIN_LED_STAT, OUTPUT);
  writeStatusLed(false);
  pinMode(PIN_BTN_MAN, INPUT_PULLUP);

  loadConfig();

  // Initialize I2C for BME280 with 25ms bus timeout so a loose wire NEVER hangs the relay!
  Wire.begin();
#ifdef WIRE_HAS_TIMEOUT
  Wire.setWireTimeout(25000, true);
#endif
  if (bmeInit()) {
    delay(25);
    bmeSampleNow();
  }
  g_lastProbeMs = millis();

  Serial.begin(115200);
#if defined(HAVE_HWSERIAL1) || defined(USBCON)
  // Dedicated Hardware UART1 on Pro Micro (RX=Pin 0, TX=Pin 1) — starts at 38400 (BE-220/M10) & auto-bauds
  Serial1.begin(GPS_BAUDS[g_gpsBaudIdx]);
  g_gpsBaudTryMs = millis();
#endif
  wdt_enable(WDTO_2S);
}

static bool isBootloaderResetPending() {
#if defined(__AVR_ATmega32U4__)
  // Arduino AVR CDC.cpp writes 0x7777 to 0x0800 (Caterina) or RAMEND-1 (LUFA)
  // and arms WDTO_120MS when the host closes the port at 1200 baud for firmware upload.
  if (*(volatile uint16_t *)0x0800 == 0x7777U) return true;
  if (*(volatile uint16_t *)(RAMEND - 1) == 0x7777U) return true;
#endif
  return false;
}

void loop() {
  if (isBootloaderResetPending()) {
    // Keep relay safely OPEN and stop petting WDT so the 120 ms software bootloader
    // reset completes cleanly without needing a physical RST-to-GND double-tap!
    setRelay(false);
    return;
  }
  wdt_reset();
  pollSerial();
  pollGps();
  updateManualButton();
  updateFsm();
  updateWeatherSensor();
  updateStatusLed();
}
