using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Threading;
using ASCOM.Utilities;

namespace ASCOM.TenMicronReset
{
    /// <summary>
    /// Snapshot of the USB controller's live state parsed from `STAT?`.
    /// </summary>
    public sealed class DeviceStatus
    {
        public string State { get; set; }
        public bool RelayClosed { get; set; }
        public int RemainingMs { get; set; }
        public bool SafetyFault { get; set; }
        public DateTime TimestampUtc { get; set; }

        public DeviceStatus()
        {
            State = "IDLE";
            TimestampUtc = DateTime.MinValue;
        }

        public bool IsIdle
        {
            get { return string.Equals(State, "IDLE", StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsPulseActive
        {
            get { return string.Equals(State, "PULSE", StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsSoftRebootActive
        {
            get { return State.StartsWith("SOFTREBOOT", StringComparison.OrdinalIgnoreCase); }
        }
    }

    /// <summary>
    /// Snapshot of live Bosch BME280 atmospheric readings parsed from `ENV?`.
    /// </summary>
    public sealed class EnvironmentReading
    {
        public double TemperatureC { get; set; }
        public double PressureHpa { get; set; }
        public double HumidityPct { get; set; }
        public double DewPointC { get; set; }
        public int SensorAgeMs { get; set; }
        public string SensorModel { get; set; }
        public DateTime TimestampUtc { get; set; }

        public EnvironmentReading()
        {
            SensorModel = "BME280";
            TimestampUtc = DateTime.MinValue;
        }
    }

    /// <summary>
    /// Snapshot of live NMEA 0183 GPS readings parsed from `GPS?`.
    /// </summary>
    public sealed class GpsReading
    {
        public bool HasFix { get; set; }
        public double LatitudeDeg { get; set; }
        public double LongitudeDeg { get; set; }
        public double AltitudeM { get; set; }
        public int Satellites { get; set; }
        public double Hdop { get; set; }
        public string UtcIso { get; set; }
        public int FixAgeMs { get; set; }
        public DateTime TimestampUtc { get; set; }

        public GpsReading()
        {
            UtcIso = string.Empty;
            Hdop = 99.99;
            TimestampUtc = DateTime.MinValue;
        }
    }

    /// <summary>
    /// Persisted driver settings stored in the ASCOM Profile Store.
    /// </summary>
    public sealed class DriverSettings
    {
        public string ComPort { get; set; }
        public int PulseMs { get; set; }
        public int SoftWaitMs { get; set; }
        public bool TraceEnabled { get; set; }
        public string MountIpAddress { get; set; }
        public int MountTcpPort { get; set; }
        public bool MountAutoSyncEnabled { get; set; }
        public bool MountSkipSyncWhileTracking { get; set; }
        public int MountSyncIntervalSec { get; set; }
        public string[] SwitchNames { get; set; }

        public DriverSettings()
        {
            ComPort = string.Empty;
            PulseMs = 1500;
            SoftWaitMs = 35000;
            TraceEnabled = true;
            MountIpAddress = string.Empty;
            MountTcpPort = 3490;
            MountAutoSyncEnabled = false;
            MountSkipSyncWhileTracking = true;
            MountSyncIntervalSec = 60;
            SwitchNames = new[]
            {
                "Power Pulse (ON/OFF)",
                "Soft Reboot Cycle",
                "Relay Contact State",
                "Mount Online (TCP:3490)",
                "Mount Power (Smart ON/OFF)"
            };
        }
    }

    /// <summary>
    /// Thread-safe shared hardware transport for the AstroSense Box (10Micron GM1000HPS V2).
    /// Shared across all COM clients connected to the ASCOM Local Server.
    /// </summary>
    internal static class SharedHardware
    {
        public const int BaudRate = 115200;
        public const string ExpectedDeviceId = "10M-USB-RST";

        // Hardware safety range limits (must match TenMicronUsbReset.ino — momentary pulses only)
        public const int MinPulseMs = 500;
        public const int MaxPulseMs = 3500;
        public const int MinSoftWaitMs = 15000;
        public const int MaxSoftWaitMs = 90000;

        private const int StatusCacheMs = 150;
        private const int EnvCacheMs = 1500;
        private const int MountOnlineCacheMs = 4000;

        private static readonly object _sync = new object();
        private static readonly object _probeSync = new object();
        private static readonly HashSet<Guid> _connectedClients = new HashSet<Guid>();
        private static SerialPort _port;
        private static TraceLogger _logger;
        private static DriverSettings _settings = new DriverSettings();
        private static DeviceStatus _cachedStatus = new DeviceStatus();
        private static EnvironmentReading _cachedEnv = new EnvironmentReading();
        private static string _firmwareVersion = "Unknown";
        private static string _lastVerifiedPort = string.Empty;
        private static DateTime _lastReconnectAttemptUtc = DateTime.MinValue;
        private static bool _cachedMountOnline;
        private static DateTime _lastMountProbeUtc = DateTime.MinValue;
        private static string _lastMountSyncSummary = "Not synced yet";
        private static DateTime _lastMountSyncUtc = DateTime.MinValue;
        private static System.Threading.Timer _mountSyncTimer;
        private static int _mountSyncInProgress;

        static SharedHardware()
        {
            LoadProfile();
            InitLogger();
        }

        public static DriverSettings Settings
        {
            get
            {
                lock (_sync)
                {
                    return new DriverSettings
                    {
                        ComPort = _settings.ComPort,
                        PulseMs = _settings.PulseMs,
                        SoftWaitMs = _settings.SoftWaitMs,
                        TraceEnabled = _settings.TraceEnabled,
                        MountIpAddress = _settings.MountIpAddress,
                        MountTcpPort = _settings.MountTcpPort,
                        MountAutoSyncEnabled = _settings.MountAutoSyncEnabled,
                        MountSkipSyncWhileTracking = _settings.MountSkipSyncWhileTracking,
                        MountSyncIntervalSec = _settings.MountSyncIntervalSec,
                        SwitchNames = (string[])_settings.SwitchNames.Clone()
                    };
                }
            }
        }

        public static string FirmwareVersion
        {
            get { lock (_sync) return _firmwareVersion; }
        }

        public static bool IsHardwareConnected
        {
            get { lock (_sync) return _port != null && _port.IsOpen; }
        }

        public static string ActiveComPortName
        {
            get { lock (_sync) return (_port != null && _port.IsOpen) ? _port.PortName : string.Empty; }
        }

        public static int ActiveClientCount
        {
            get { lock (_sync) return _connectedClients.Count; }
        }

        /// <summary>
        /// Rate-limited automatic recovery when clients remain connected across a transient USB drop.
        /// Returns true if hardware is open or was successfully re-opened.
        /// </summary>
        public static bool TryReconnectIfNeeded()
        {
            lock (_sync)
            {
                if (_port != null && _port.IsOpen) return true;
                if (_connectedClients.Count == 0) return false;
                if ((DateTime.UtcNow - _lastReconnectAttemptUtc).TotalSeconds < 3.0) return false;

                _lastReconnectAttemptUtc = DateTime.UtcNow;
                try
                {
                    TryAutoReconnectLocked();
                    if (_port != null && _port.IsOpen)
                    {
                        UpdateMountSyncTimerLocked();
                        Log("Serial", "Auto-reconnected cleanly on " + _port.PortName);
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Log("Serial", "Auto-reconnect attempt deferred: " + ex.Message);
                    ClosePortLocked();
                }
                return false;
            }
        }

        public static string LastMountSyncSummary
        {
            get { lock (_sync) return _lastMountSyncSummary; }
        }

        public static DateTime LastMountSyncUtc
        {
            get { lock (_sync) return _lastMountSyncUtc; }
        }

        public static bool CachedMountOnline
        {
            get { lock (_probeSync) return _cachedMountOnline; }
        }

        public static bool HasValidMountProbe
        {
            get { lock (_probeSync) return _lastMountProbeUtc != DateTime.MinValue; }
        }

        public static void InvalidateMountOnlineCache()
        {
            lock (_probeSync) { _lastMountProbeUtc = DateTime.MinValue; }
        }

        /// <summary>
        /// Checks whether the 10Micron mount is powered ON and responding on TCP:3490.
        /// Never holds the serial _sync lock while probing Ethernet, so USB telemetry never stalls.
        /// </summary>
        public static bool IsMountOnline(bool forceRefresh = false)
        {
            DriverSettings cfg = Settings;
            if (string.IsNullOrWhiteSpace(cfg.MountIpAddress))
            {
                lock (_probeSync)
                {
                    _cachedMountOnline = false;
                    _lastMountProbeUtc = DateTime.MinValue;
                }
                return false;
            }

            lock (_probeSync)
            {
                if (!forceRefresh &&
                    _lastMountProbeUtc != DateTime.MinValue &&
                    (DateTime.UtcNow - _lastMountProbeUtc).TotalMilliseconds < MountOnlineCacheMs)
                {
                    return _cachedMountOnline;
                }
            }

            bool online = TenMicronMountSync.ProbeMountOnline(cfg.MountIpAddress, cfg.MountTcpPort);
            lock (_probeSync)
            {
                _cachedMountOnline = online;
                _lastMountProbeUtc = DateTime.UtcNow;
            }
            return online;
        }

        /// <summary>
        /// Idempotent Smart Power ON / Graceful Power OFF using live TCP:3490 mount reachability.
        /// Never pulses if the mount is already in the requested power state.
        /// </summary>
        public static string TriggerSmartPower(bool turnOn)
        {
            DriverSettings cfg = Settings;
            if (string.IsNullOrWhiteSpace(cfg.MountIpAddress))
            {
                throw new ASCOM.InvalidValueException(
                    "SmartPower",
                    "MountIpAddress empty",
                    "Configure the 10Micron Mount IP in Settings to use Smart Power ON/OFF (or use Switch 0 Raw Power Pulse).");
            }

            bool online = IsMountOnline(forceRefresh: true);
            if (turnOn)
            {
                if (online)
                {
                    string msg = "Mount at " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + " is already ONLINE — Smart Power ON skipped (no pulse sent).";
                    Log("SmartPower", msg);
                    return msg;
                }
                TriggerPulse();
                InvalidateMountOnlineCache();
                string onMsg = "Mount was OFFLINE — sent " + cfg.PulseMs + " ms Smart Power ON pulse.";
                Log("SmartPower", onMsg);
                return onMsg;
            }
            else
            {
                if (!online)
                {
                    string msg = "Mount at " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + " is already OFFLINE — Smart Power OFF skipped (no pulse sent).";
                    Log("SmartPower", msg);
                    return msg;
                }
                TriggerPulse();
                InvalidateMountOnlineCache();
                string offMsg = "Mount was ONLINE — sent " + cfg.PulseMs + " ms Smart Graceful Power OFF pulse.";
                Log("SmartPower", offMsg);
                return offMsg;
            }
        }

        private static void RecordMountSync(string summary)
        {
            lock (_sync)
            {
                _lastMountSyncSummary = summary ?? string.Empty;
                _lastMountSyncUtc = DateTime.UtcNow;
            }
        }

        private static void InitLogger()
        {
            if (_logger == null)
            {
                _logger = new TraceLogger("", "TenMicronReset.Switch");
            }
            _logger.Enabled = _settings.TraceEnabled;
        }

        public static void Log(string category, string message)
        {
            lock (_sync)
            {
                InitLogger();
                _logger.LogMessage(category, message);
            }
        }

        public static void LoadProfile()
        {
            lock (_sync)
            {
                var defaults = new DriverSettings();
                try
                {
                    using (var profile = new Profile())
                    {
                        profile.DeviceType = "Switch";
                        if (profile.IsRegistered(Switch.DriverProgId))
                        {
                            defaults.ComPort = profile.GetValue(Switch.DriverProgId, "ComPort", string.Empty, string.Empty);
                            defaults.PulseMs = ParseBoundedInt(profile.GetValue(Switch.DriverProgId, "PulseMs", string.Empty, "1500"), MinPulseMs, MaxPulseMs, 1500);
                            defaults.SoftWaitMs = ParseBoundedInt(profile.GetValue(Switch.DriverProgId, "SoftWaitMs", string.Empty, "35000"), MinSoftWaitMs, MaxSoftWaitMs, 35000);
                            defaults.TraceEnabled = string.Equals(profile.GetValue(Switch.DriverProgId, "TraceEnabled", string.Empty, "true"), "true", StringComparison.OrdinalIgnoreCase);
                            defaults.MountIpAddress = profile.GetValue(Switch.DriverProgId, "MountIpAddress", string.Empty, string.Empty);
                            defaults.MountTcpPort = ParseBoundedInt(profile.GetValue(Switch.DriverProgId, "MountTcpPort", string.Empty, "3490"), 1, 65535, 3490);
                            defaults.MountAutoSyncEnabled = string.Equals(profile.GetValue(Switch.DriverProgId, "MountAutoSyncEnabled", string.Empty, "false"), "true", StringComparison.OrdinalIgnoreCase);
                            defaults.MountSkipSyncWhileTracking = string.Equals(profile.GetValue(Switch.DriverProgId, "MountSkipSyncWhileTracking", string.Empty, "true"), "true", StringComparison.OrdinalIgnoreCase);
                            defaults.MountSyncIntervalSec = ParseBoundedInt(profile.GetValue(Switch.DriverProgId, "MountSyncIntervalSec", string.Empty, "60"), 15, 600, 60);

                            for (int i = 0; i < defaults.SwitchNames.Length; i++)
                            {
                                string savedName = profile.GetValue(Switch.DriverProgId, "SwitchName_" + i, string.Empty, defaults.SwitchNames[i]);
                                if (!string.IsNullOrWhiteSpace(savedName))
                                {
                                    defaults.SwitchNames[i] = savedName;
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Fall back to defaults if profile has not been registered yet
                }

                _settings = defaults;
                InitLogger();
            }
        }

        public static void SaveProfile(DriverSettings newSettings)
        {
            lock (_sync)
            {
                _settings = new DriverSettings
                {
                    ComPort = newSettings.ComPort ?? string.Empty,
                    PulseMs = Clamp(newSettings.PulseMs, MinPulseMs, MaxPulseMs),
                    SoftWaitMs = Clamp(newSettings.SoftWaitMs, MinSoftWaitMs, MaxSoftWaitMs),
                    TraceEnabled = newSettings.TraceEnabled,
                    MountIpAddress = (newSettings.MountIpAddress ?? string.Empty).Trim(),
                    MountTcpPort = Clamp(newSettings.MountTcpPort, 1, 65535),
                    MountAutoSyncEnabled = newSettings.MountAutoSyncEnabled,
                    MountSkipSyncWhileTracking = newSettings.MountSkipSyncWhileTracking,
                    MountSyncIntervalSec = Clamp(newSettings.MountSyncIntervalSec, 15, 600),
                    SwitchNames = (string[])newSettings.SwitchNames.Clone()
                };

                InitLogger();
                InvalidateMountOnlineCache();
                UpdateMountSyncTimerLocked();

                using (var profile = new Profile())
                {
                    profile.DeviceType = "Switch";
                    if (!profile.IsRegistered(Switch.DriverProgId))
                    {
                        profile.Register(Switch.DriverProgId, Switch.DriverDescription);
                    }
                    profile.WriteValue(Switch.DriverProgId, "ComPort", _settings.ComPort);
                    profile.WriteValue(Switch.DriverProgId, "PulseMs", _settings.PulseMs.ToString(CultureInfo.InvariantCulture));
                    profile.WriteValue(Switch.DriverProgId, "SoftWaitMs", _settings.SoftWaitMs.ToString(CultureInfo.InvariantCulture));
                    profile.WriteValue(Switch.DriverProgId, "TraceEnabled", _settings.TraceEnabled ? "true" : "false");
                    profile.WriteValue(Switch.DriverProgId, "MountIpAddress", _settings.MountIpAddress);
                    profile.WriteValue(Switch.DriverProgId, "MountTcpPort", _settings.MountTcpPort.ToString(CultureInfo.InvariantCulture));
                    profile.WriteValue(Switch.DriverProgId, "MountAutoSyncEnabled", _settings.MountAutoSyncEnabled ? "true" : "false");
                    profile.WriteValue(Switch.DriverProgId, "MountSkipSyncWhileTracking", _settings.MountSkipSyncWhileTracking ? "true" : "false");
                    profile.WriteValue(Switch.DriverProgId, "MountSyncIntervalSec", _settings.MountSyncIntervalSec.ToString(CultureInfo.InvariantCulture));

                    for (int i = 0; i < _settings.SwitchNames.Length; i++)
                    {
                        profile.WriteValue(Switch.DriverProgId, "SwitchName_" + i, _settings.SwitchNames[i]);
                    }
                }
            }
        }

        public static void SetSwitchName(short id, string name)
        {
            lock (_sync)
            {
                _settings.SwitchNames[id] = name;
                using (var profile = new Profile())
                {
                    profile.DeviceType = "Switch";
                    if (profile.IsRegistered(Switch.DriverProgId))
                    {
                        profile.WriteValue(Switch.DriverProgId, "SwitchName_" + id, name);
                    }
                }
            }
        }

        public static string GetSwitchName(short id)
        {
            lock (_sync)
            {
                return _settings.SwitchNames[id];
            }
        }

        public static void Connect(Guid clientId)
        {
            lock (_sync)
            {
                if (_connectedClients.Contains(clientId) && _port != null && _port.IsOpen)
                {
                    return;
                }

                if (_port == null || !_port.IsOpen)
                {
                    string targetPort = _settings.ComPort;
                    if (string.IsNullOrWhiteSpace(targetPort))
                    {
                        targetPort = AutoDetectPortLocked();
                        if (string.IsNullOrWhiteSpace(targetPort))
                        {
                            throw new ASCOM.NotConnectedException(
                                "No 10Micron USB Reset Controller found. Plug in the USB-C cable or select the COM port manually.");
                        }
                    }

                    OpenAndVerifyPortLocked(targetPort);
                }

                _connectedClients.Add(clientId);
                UpdateMountSyncTimerLocked();
                Log("Connect", "Client " + clientId + " connected. Active clients: " + _connectedClients.Count);
            }
        }

        public static void Disconnect(Guid clientId)
        {
            lock (_sync)
            {
                _connectedClients.Remove(clientId);
                Log("Disconnect", "Client " + clientId + " disconnected. Remaining clients: " + _connectedClients.Count);

                if (_connectedClients.Count == 0)
                {
                    StopMountSyncTimerLocked();
                    ClosePortLocked();
                }
            }
        }

        public static void Shutdown()
        {
            lock (_sync)
            {
                _connectedClients.Clear();
                StopMountSyncTimerLocked();
                ClosePortLocked();
                if (_logger != null)
                {
                    _logger.Dispose();
                    _logger = null;
                }
            }
        }

        private static void StopMountSyncTimerLocked()
        {
            if (_mountSyncTimer != null)
            {
                try { _mountSyncTimer.Dispose(); } catch { }
                _mountSyncTimer = null;
            }
        }

        private static void UpdateMountSyncTimerLocked()
        {
            StopMountSyncTimerLocked();
            if (_port != null && _port.IsOpen &&
                _settings.MountAutoSyncEnabled &&
                !string.IsNullOrWhiteSpace(_settings.MountIpAddress))
            {
                int periodMs = Clamp(_settings.MountSyncIntervalSec, 15, 600) * 1000;
                _mountSyncTimer = new System.Threading.Timer(OnMountAutoSyncTick, null, 3000, periodMs);
                Log("MountSync", "Auto-sync timer started -> " + _settings.MountIpAddress + ":" + _settings.MountTcpPort + " every " + _settings.MountSyncIntervalSec + "s");
            }
        }

        private static void OnMountAutoSyncTick(object state)
        {
            if (Interlocked.Exchange(ref _mountSyncInProgress, 1) != 0) return;
            try
            {
                DriverSettings cfg = Settings;
                if (!cfg.MountAutoSyncEnabled || string.IsNullOrWhiteSpace(cfg.MountIpAddress))
                {
                    return;
                }
                if (!IsHardwareConnected && !TryReconnectIfNeeded())
                {
                    return;
                }
                EnvironmentReading env = GetEnvironment(forceRefresh: true);
                string summary = TenMicronMountSync.PushWeather(
                    cfg.MountIpAddress,
                    cfg.MountTcpPort,
                    env,
                    skipIfTracking: cfg.MountSkipSyncWhileTracking);
                RecordMountSync(summary);
            }
            catch (Exception ex)
            {
                // Mount may be powered off/sleeping; log quietly and retry next interval
                Log("MountSync", "Auto-sync skipped: " + ex.Message);
                RecordMountSync("Auto-sync skipped: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _mountSyncInProgress, 0);
            }
        }

        public static string SyncWeatherToMountNow(string portNameOverride = null, string ipOverride = null, int portOverride = 0)
        {
            DriverSettings cfg = Settings;
            string host = !string.IsNullOrWhiteSpace(ipOverride) ? ipOverride.Trim() : cfg.MountIpAddress;
            int tcpPort = portOverride > 0 ? portOverride : cfg.MountTcpPort;

            EnvironmentReading env;
            if (IsHardwareConnected)
            {
                env = GetEnvironment(forceRefresh: true);
            }
            else
            {
                string com = !string.IsNullOrWhiteSpace(portNameOverride) ? portNameOverride.Trim() : cfg.ComPort;
                if (string.IsNullOrWhiteSpace(com))
                {
                    com = AutoDetectPort();
                    if (string.IsNullOrWhiteSpace(com))
                    {
                        throw new ASCOM.NotConnectedException("No 10Micron USB Reset Controller found.");
                    }
                }
                string raw = RunDirectBenchCommand(com, "ENV?");
                env = ParseEnvironment(raw);
            }
            string summary = TenMicronMountSync.PushWeather(host, tcpPort, env);
            RecordMountSync(summary);
            return summary;
        }

        public static string SyncGpsToMountNow(string portNameOverride = null, string ipOverride = null, int portOverride = 0)
        {
            DriverSettings cfg = Settings;
            string host = !string.IsNullOrWhiteSpace(ipOverride) ? ipOverride.Trim() : cfg.MountIpAddress;
            int tcpPort = portOverride > 0 ? portOverride : cfg.MountTcpPort;

            GpsReading gps;
            if (IsHardwareConnected)
            {
                gps = GetGps();
            }
            else
            {
                string com = !string.IsNullOrWhiteSpace(portNameOverride) ? portNameOverride.Trim() : cfg.ComPort;
                if (string.IsNullOrWhiteSpace(com))
                {
                    com = AutoDetectPort();
                    if (string.IsNullOrWhiteSpace(com))
                    {
                        throw new ASCOM.NotConnectedException("No 10Micron USB Reset Controller found.");
                    }
                }
                string raw = RunDirectBenchCommand(com, "GPS?");
                gps = ParseGps(raw);
            }
            string summary = TenMicronMountSync.PushGpsSite(host, tcpPort, gps);
            RecordMountSync(summary);
            return summary;
        }

        public static string AutoDetectPort()
        {
            lock (_sync)
            {
                return AutoDetectPortLocked();
            }
        }

        private static SerialPort CreateConfiguredPort(string portName, bool dtrEnable)
        {
            // Compatibility across BOTH Arduino boards:
            //   - Arduino Nano V3.0 (ATmega328P + CH340/FT232): DtrEnable = false prevents
            //     auto-reset when ASCOM connects or reconnects!
            //   - Arduino Micro / Pro Micro (ATmega32U4 Native USB CDC): DtrEnable = true is
            //     required for CDC responses (and never resets ATmega32U4 at 115200 baud).
            return new SerialPort(portName, BaudRate, Parity.None, 8, StopBits.One)
            {
                Handshake = Handshake.None,
                DtrEnable = dtrEnable,
                RtsEnable = false,
                NewLine = "\n",
                Encoding = Encoding.ASCII,
                ReadTimeout = 2000,
                WriteTimeout = 1000
            };
        }

        private static bool TryHandshake(SerialPort sp, int maxAttempts, out string idResponse)
        {
            idResponse = string.Empty;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                try
                {
                    sp.DiscardInBuffer();
                    sp.WriteLine("ID?");
                    string resp = sp.ReadLine().Trim();
                    if (resp.StartsWith("OK:" + ExpectedDeviceId + ",", StringComparison.OrdinalIgnoreCase))
                    {
                        idResponse = resp;
                        return true;
                    }
                }
                catch
                {
                    // Allow Nano bootloader to finish if it happened to reset on initial USB open
                    Thread.Sleep(250);
                }
            }
            return false;
        }

        private static string AutoDetectPortLocked()
        {
            string[] ports = SerialPort.GetPortNames();
            Array.Sort(ports, StringComparer.OrdinalIgnoreCase);

            // Fast-path: if already open on a valid port, return it immediately
            if (_port != null && _port.IsOpen)
            {
                return _port.PortName;
            }

            // Pass 1 (Zero-Reset Safe): Probe all ports with DTR=false first so we never
            // toggle DTR on unrelated observatory Arduino devices (focusers, flat panels, etc.).
            var silentPorts = new List<string>();
            foreach (string portName in ports)
            {
                try
                {
                    using (SerialPort probe = CreateConfiguredPort(portName, dtrEnable: false))
                    {
                        probe.ReadTimeout = 450;
                        probe.Open();
                        Thread.Sleep(80);
                        string resp;
                        if (TryHandshake(probe, 1, out resp))
                        {
                            Log("AutoDetect", "Detected device on " + portName + " (DTR=false) -> " + resp);
                            return portName;
                        }
                        // Only add to Pass 2 if port opened cleanly and returned no conflicting device ID
                        silentPorts.Add(portName);
                    }
                }
                catch
                {
                    // Port busy (already used by mount/focuser/camera) — skip cleanly
                }
            }

            // Pass 2 (ATmega32U4 CDC): Only probe ports that were idle/silent in Pass 1 with DTR=true
            // Prefer the last-verified port first if present
            if (!string.IsNullOrEmpty(_lastVerifiedPort))
            {
                int idx = silentPorts.FindIndex(p => string.Equals(p, _lastVerifiedPort, StringComparison.OrdinalIgnoreCase));
                if (idx > 0)
                {
                    string preferred = silentPorts[idx];
                    silentPorts.RemoveAt(idx);
                    silentPorts.Insert(0, preferred);
                }
            }

            foreach (string portName in silentPorts)
            {
                try
                {
                    using (SerialPort probe = CreateConfiguredPort(portName, dtrEnable: true))
                    {
                        probe.ReadTimeout = 500;
                        probe.Open();
                        Thread.Sleep(80);
                        string resp;
                        if (TryHandshake(probe, 2, out resp))
                        {
                            Log("AutoDetect", "Detected device on " + portName + " (DTR=true) -> " + resp);
                            return portName;
                        }
                    }
                }
                catch
                {
                    // Not our device
                }
            }

            return string.Empty;
        }

        private static void OpenAndVerifyPortLocked(string portName)
        {
            ClosePortLocked();
            Log("Serial", "Opening " + portName + " at " + BaudRate + " baud...");

            // Try DtrEnable=false first (prevents reset on Arduino Nano V3.0 ATmega328P),
            // then fall back to DtrEnable=true (for ATmega32U4 Micro/Pro Micro).
            Exception lastError = null;
            foreach (bool dtr in new[] { false, true })
            {
                SerialPort sp = CreateConfiguredPort(portName, dtr);
                try
                {
                    sp.ReadTimeout = 700;
                    sp.Open();
                    Thread.Sleep(dtr ? 120 : 80);
                    sp.DiscardInBuffer();
                    sp.DiscardOutBuffer();

                    string resp;
                    if (TryHandshake(sp, dtr ? 6 : 3, out resp))
                    {
                        sp.ReadTimeout = 2000;
                        string[] parts = resp.Substring(3).Split(',');
                        _firmwareVersion = parts.Length >= 2 ? parts[1] : "1.0.0";
                        _port = sp;
                        _lastVerifiedPort = portName;
                        _cachedStatus = new DeviceStatus();
                        Log("Serial", "Handshake verified on " + portName + " (DTR=" + dtr + ", FW " + _firmwareVersion + ")");
                        return;
                    }
                    sp.Dispose();
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    try { sp.Dispose(); } catch { }
                }
            }

            throw new ASCOM.DriverException(
                "Could not verify 10Micron USB Reset Controller on " + portName +
                (lastError != null ? " (" + lastError.Message + ")" : "."));
        }

        private static void ClosePortLocked()
        {
            if (_port != null)
            {
                try
                {
                    if (_port.IsOpen) _port.Close();
                    _port.Dispose();
                }
                catch
                {
                    // Ignore cleanup errors
                }
                _port = null;
            }
        }

        private static void TryAutoReconnectLocked()
        {
            string targetPort = _settings.ComPort;
            if (string.IsNullOrWhiteSpace(targetPort) && !string.IsNullOrWhiteSpace(_lastVerifiedPort))
            {
                // Try the previously verified port first before scanning all COM ports
                try
                {
                    OpenAndVerifyPortLocked(_lastVerifiedPort);
                    return;
                }
                catch
                {
                    ClosePortLocked();
                }
            }
            if (string.IsNullOrWhiteSpace(targetPort))
            {
                targetPort = AutoDetectPortLocked();
            }
            if (!string.IsNullOrWhiteSpace(targetPort))
            {
                OpenAndVerifyPortLocked(targetPort);
            }
        }

        public static string SendCommand(string command, bool invalidateCache = true)
        {
            lock (_sync)
            {
                if ((_port == null || !_port.IsOpen) && _connectedClients.Count > 0)
                {
                    try { TryAutoReconnectLocked(); } catch { }
                }

                if (_port == null || !_port.IsOpen)
                {
                    throw new ASCOM.NotConnectedException("USB Reset Controller serial port is not open.");
                }

                string reply = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        Log("TX", command);
                        _port.DiscardInBuffer();
                        _port.WriteLine(command);
                        reply = _port.ReadLine().Trim();
                        Log("RX", reply);
                        break;
                    }
                    catch (Exception ex)
                    {
                        bool isTransportError =
                            ex is System.IO.IOException ||
                            ex is UnauthorizedAccessException ||
                            ex is InvalidOperationException ||
                            ex is TimeoutException;
                        if (!isTransportError)
                        {
                            throw;
                        }

                        Log("Serial", "I/O error on '" + command + "': " + ex.Message + " — closing stale port.");
                        ClosePortLocked();

                        // Retry once automatically for safe read-only queries; never auto-retry relay triggers
                        bool isReadOnlyQuery = command.EndsWith("?", StringComparison.Ordinal);
                        if (attempt == 0 && isReadOnlyQuery && _connectedClients.Count > 0)
                        {
                            try
                            {
                                Thread.Sleep(150);
                                TryAutoReconnectLocked();
                                if (_port != null && _port.IsOpen)
                                {
                                    continue;
                                }
                            }
                            catch
                            {
                                ClosePortLocked();
                            }
                        }

                        throw new ASCOM.DriverException("Serial communication error on '" + command + "': " + ex.Message, ex);
                    }
                }

                if (invalidateCache)
                {
                    _cachedStatus.TimestampUtc = DateTime.MinValue;
                }

                if (reply.StartsWith("ERR:", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ASCOM.DriverException("Device rejected command '" + command + "' with " + reply);
                }

                return reply;
            }
        }

        public static DeviceStatus GetStatus(bool forceRefresh = false)
        {
            lock (_sync)
            {
                if (!forceRefresh &&
                    _cachedStatus.TimestampUtc != DateTime.MinValue &&
                    (DateTime.UtcNow - _cachedStatus.TimestampUtc).TotalMilliseconds < StatusCacheMs)
                {
                    return _cachedStatus;
                }

                string reply = SendCommand("STAT?", invalidateCache: false);
                _cachedStatus = ParseStatus(reply);
                return _cachedStatus;
            }
        }

        public static EnvironmentReading GetEnvironment(bool forceRefresh = false)
        {
            lock (_sync)
            {
                if (!forceRefresh &&
                    _cachedEnv.TimestampUtc != DateTime.MinValue &&
                    (DateTime.UtcNow - _cachedEnv.TimestampUtc).TotalMilliseconds < EnvCacheMs)
                {
                    return _cachedEnv;
                }

                string reply = SendCommand("ENV?", invalidateCache: false);
                _cachedEnv = ParseEnvironment(reply);
                return _cachedEnv;
            }
        }

        public static EnvironmentReading TryGetCachedEnvironment()
        {
            lock (_sync)
            {
                return _cachedEnv.TimestampUtc != DateTime.MinValue ? _cachedEnv : null;
            }
        }

        public static GpsReading GetGps()
        {
            lock (_sync)
            {
                string reply = SendCommand("GPS?", invalidateCache: false);
                return ParseGps(reply);
            }
        }

        public static void TriggerPulse()
        {
            lock (_sync)
            {
                SendCommand("PULSE " + _settings.PulseMs.ToString(CultureInfo.InvariantCulture));
            }
        }

        public static void TriggerSoftReboot()
        {
            lock (_sync)
            {
                string cmd = string.Format(
                    CultureInfo.InvariantCulture,
                    "SOFTREBOOT {0} {1} {2}",
                    _settings.PulseMs,
                    _settings.SoftWaitMs,
                    _settings.PulseMs);
                SendCommand(cmd);
            }
        }

        public static void TriggerAbort()
        {
            lock (_sync)
            {
                SendCommand("ABORT");
            }
        }

        private static string RunTempCommandLocked(string portName, string command)
        {
            foreach (bool dtr in new[] { false, true })
            {
                try
                {
                    using (SerialPort temp = CreateConfiguredPort(portName, dtr))
                    {
                        temp.ReadTimeout = 800;
                        temp.Open();
                        Thread.Sleep(80);
                        string idResp;
                        if (TryHandshake(temp, dtr ? 5 : 2, out idResp))
                        {
                            temp.ReadTimeout = 2000;
                            temp.DiscardInBuffer();
                            temp.WriteLine(command);
                            return temp.ReadLine().Trim();
                        }
                    }
                }
                catch
                {
                    // Retry with alternate DTR setting
                }
            }
            throw new ASCOM.DriverException("Failed to communicate with controller on " + portName);
        }

        public static void SyncConfigToDeviceEeprom(string portName, DriverSettings cfg)
        {
            lock (_sync)
            {
                string cmd = string.Format(
                    CultureInfo.InvariantCulture,
                    "CFG {0} {1}",
                    Clamp(cfg.PulseMs, MinPulseMs, MaxPulseMs),
                    Clamp(cfg.SoftWaitMs, MinSoftWaitMs, MaxSoftWaitMs));

                if (_port != null && _port.IsOpen &&
                    string.Equals(_port.PortName, portName, StringComparison.OrdinalIgnoreCase))
                {
                    SendCommand(cmd);
                    return;
                }

                string resp = RunTempCommandLocked(portName, cmd);
                if (!resp.StartsWith("OK:", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ASCOM.DriverException("Failed to save EEPROM config: " + resp);
                }
            }
        }

        public static string RunDirectBenchCommand(string portName, string command)
        {
            lock (_sync)
            {
                if (_port != null && _port.IsOpen &&
                    string.Equals(_port.PortName, portName, StringComparison.OrdinalIgnoreCase))
                {
                    return SendCommand(command);
                }

                return RunTempCommandLocked(portName, command);
            }
        }

        /// <summary>
        /// Executes multiple diagnostic queries over a single serial open/handshake/close session.
        /// </summary>
        public static string[] RunDirectBenchBatch(string portName, string[] commands)
        {
            lock (_sync)
            {
                string[] results = new string[commands.Length];
                if (_port != null && _port.IsOpen &&
                    string.Equals(_port.PortName, portName, StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < commands.Length; i++)
                    {
                        try { results[i] = SendCommand(commands[i], invalidateCache: false); }
                        catch (Exception ex) { results[i] = "ERR:" + ex.Message; }
                    }
                    return results;
                }

                foreach (bool dtr in new[] { false, true })
                {
                    try
                    {
                        using (SerialPort temp = CreateConfiguredPort(portName, dtr))
                        {
                            temp.ReadTimeout = 800;
                            temp.Open();
                            Thread.Sleep(80);
                            string idResp;
                            if (TryHandshake(temp, dtr ? 5 : 2, out idResp))
                            {
                                temp.ReadTimeout = 2000;
                                for (int i = 0; i < commands.Length; i++)
                                {
                                    if (string.Equals(commands[i], "ID?", StringComparison.OrdinalIgnoreCase))
                                    {
                                        results[i] = idResp;
                                        continue;
                                    }
                                    try
                                    {
                                        temp.DiscardInBuffer();
                                        temp.WriteLine(commands[i]);
                                        results[i] = temp.ReadLine().Trim();
                                    }
                                    catch (Exception ex)
                                    {
                                        results[i] = "ERR:" + ex.Message;
                                    }
                                }
                                return results;
                            }
                        }
                    }
                    catch
                    {
                        // Retry with alternate DTR setting
                    }
                }
                throw new ASCOM.DriverException("Failed to communicate with controller on " + portName);
            }
        }

        private static GpsReading ParseGps(string reply)
        {
            var gps = new GpsReading { TimestampUtc = DateTime.UtcNow };
            if (!reply.StartsWith("OK:", StringComparison.OrdinalIgnoreCase))
            {
                throw new ASCOM.DriverException("Malformed GPS? response: " + reply);
            }

            string payload = reply.Substring(3);
            string[] tokens = payload.Split(',');
            foreach (string token in tokens)
            {
                int eq = token.IndexOf('=');
                if (eq <= 0) continue;
                string key = token.Substring(0, eq).Trim().ToUpperInvariant();
                string val = token.Substring(eq + 1).Trim();
                double dval;
                int ival;

                switch (key)
                {
                    case "FIX":
                        gps.HasFix = (val == "1");
                        break;
                    case "LAT":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            gps.LatitudeDeg = dval;
                        break;
                    case "LON":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            gps.LongitudeDeg = dval;
                        break;
                    case "ALT":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            gps.AltitudeM = dval;
                        break;
                    case "SATS":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ival))
                            gps.Satellites = ival;
                        break;
                    case "HDOP":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            gps.Hdop = dval;
                        break;
                    case "UTC":
                        gps.UtcIso = val;
                        break;
                    case "AGE":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ival))
                            gps.FixAgeMs = ival;
                        break;
                }
            }

            return gps;
        }

        private static EnvironmentReading ParseEnvironment(string reply)
        {
            var env = new EnvironmentReading { TimestampUtc = DateTime.UtcNow };
            if (!reply.StartsWith("OK:", StringComparison.OrdinalIgnoreCase))
            {
                throw new ASCOM.DriverException("Malformed ENV? response: " + reply);
            }

            string payload = reply.Substring(3);
            string[] tokens = payload.Split(',');
            foreach (string token in tokens)
            {
                int eq = token.IndexOf('=');
                if (eq <= 0) continue;
                string key = token.Substring(0, eq).Trim().ToUpperInvariant();
                string val = token.Substring(eq + 1).Trim();
                double dval;
                int ival;

                switch (key)
                {
                    case "TEMP":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            env.TemperatureC = dval;
                        break;
                    case "PRES":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            env.PressureHpa = dval;
                        break;
                    case "HUM":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            env.HumidityPct = Math.Max(0.0, Math.Min(100.0, dval));
                        break;
                    case "DEWP":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out dval))
                            env.DewPointC = dval;
                        break;
                    case "AGE":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ival))
                            env.SensorAgeMs = ival;
                        break;
                    case "SENS":
                        env.SensorModel = val;
                        break;
                }
            }

            return env;
        }

        private static DeviceStatus ParseStatus(string reply)
        {
            var status = new DeviceStatus { TimestampUtc = DateTime.UtcNow };
            if (!reply.StartsWith("OK:", StringComparison.OrdinalIgnoreCase))
            {
                throw new ASCOM.DriverException("Malformed STAT? response: " + reply);
            }

            string payload = reply.Substring(3);
            string[] tokens = payload.Split(',');
            foreach (string token in tokens)
            {
                int eq = token.IndexOf('=');
                if (eq <= 0) continue;
                string key = token.Substring(0, eq).Trim().ToUpperInvariant();
                string val = token.Substring(eq + 1).Trim();

                switch (key)
                {
                    case "STATE":
                        status.State = val;
                        break;
                    case "RLY":
                        status.RelayClosed = (val == "1");
                        break;
                    case "REM":
                        int rem;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out rem))
                            status.RemainingMs = rem;
                        break;
                    case "ERR":
                        status.SafetyFault = (val == "1");
                        break;
                }
            }

            return status;
        }

        private static int ParseBoundedInt(string raw, int min, int max, int fallback)
        {
            int parsed;
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return fallback;
            return Clamp(parsed, min, max);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
