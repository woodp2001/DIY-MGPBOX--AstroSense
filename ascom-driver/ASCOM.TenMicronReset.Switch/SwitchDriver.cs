#if !STANDALONE_NO_ASCOM
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ASCOM.DeviceInterface;

namespace ASCOM.TenMicronReset
{
    /// <summary>
    /// ASCOM Switch Driver for the 10Micron GM1000HPS V2 USB Remote Switch &amp; Reset Controller.
    /// Implements ISwitchV3 (ASCOM Platform 7, backward compatible with ISwitchV2 / Platform 6).
    /// </summary>
    [Guid("A9E7D412-5C8B-4F31-9B10-10A1C0D00003")]
    [ProgId("ASCOM.TenMicronReset.Switch")]
    [ClassInterface(ClassInterfaceType.None)]
    [ComVisible(true)]
#if ASCOM_PLATFORM_7
    public sealed class Switch : ReferenceCountedObject, ISwitchV3, IDisposable
#else
    public sealed class Switch : ReferenceCountedObject, ISwitchV2, IDisposable
#endif
    {
        public const string DriverProgId = "ASCOM.TenMicronReset.Switch";
        public const string DriverDescription = "AstroSense Box — 10Micron Switch";
        private const short SwitchCount = 5;

        private const short SwPowerPulse  = 0;
        private const short SwSoftReboot  = 1;
        private const short SwRelayState  = 2;
        private const short SwMountOnline = 3;
        private const short SwSmartPower  = 4;

        private static readonly string[] SwitchDescriptions =
        {
            "Unconditional momentary 1.5s pulse on 10Micron V2 EXT. SWITCH (raw toggle ON/OFF; always works even if mount is frozen). Set False to abort.",
            "Unconditional autonomous Soft Reboot Cycle: 1.5s graceful shutdown pulse, waits 35s, then 1.5s boot pulse. Set False to abort.",
            "Read-only real-time telemetry of physical isolated relay contact (True = Closed/Shorted, False = Open).",
            "Read-only live 10Micron mount reachability over Ethernet TCP:3490 (True = Mount Online, False = Mount Offline or IP unset).",
            "Idempotent Smart Mount Power (requires Mount IP in Settings): True = Power ON only if Offline; False = Graceful Power OFF only if Online."
        };

        private readonly Guid _clientId = Guid.NewGuid();
        private bool _connected;
        private bool _disposed;

        public Switch()
        {
            SharedHardware.Log("Switch", "Driver instance created (" + _clientId + ")");
        }

        #region Common ASCOM Properties & Methods

        public bool Connected
        {
            get
            {
                if (!_connected) return false;
                if (SharedHardware.IsHardwareConnected) return true;
                return SharedHardware.TryReconnectIfNeeded();
            }
            set
            {
                if (value == _connected && (!value || SharedHardware.IsHardwareConnected))
                {
                    return;
                }

                if (value)
                {
                    SharedHardware.Connect(_clientId);
                    _connected = true;
                }
                else
                {
                    _connected = false;
                    SharedHardware.Disconnect(_clientId);
                }
            }
        }

#if ASCOM_PLATFORM_7
        public void Connect()
        {
            Connected = true;
        }

        public void Disconnect()
        {
            Connected = false;
        }

        public bool Connecting
        {
            get { return false; }
        }

        public IStateValueCollection DeviceState
        {
            get
            {
                var states = new StateValueCollection();
                if (Connected)
                {
                    DeviceStatus st = SharedHardware.GetStatus();
                    bool mountOnline = SharedHardware.IsMountOnline();
                    states.Add(new StateValue("GetSwitch0", st.IsPulseActive));
                    states.Add(new StateValue("GetSwitch1", st.IsSoftRebootActive));
                    states.Add(new StateValue("GetSwitch2", st.RelayClosed));
                    states.Add(new StateValue("GetSwitch3", mountOnline));
                    states.Add(new StateValue("GetSwitch4", mountOnline));
                    states.Add(new StateValue("TimeStamp", DateTime.UtcNow));
                }
                return states;
            }
        }
#endif

        public string Description
        {
            get { return DriverDescription; }
        }

        public string DriverInfo
        {
            get
            {
                return "ASCOM Local Server Switch Driver for 10Micron GM1000HPS V2 USB Reset Controller. " +
                       "Firmware: " + SharedHardware.FirmwareVersion;
            }
        }

        public string DriverVersion
        {
            get { return "1.3"; }
        }

#if ASCOM_PLATFORM_7
        public short InterfaceVersion
        {
            get { return 3; }
        }
#else
        public short InterfaceVersion
        {
            get { return 2; }
        }
#endif

        public string Name
        {
            get { return "10Micron GM1000HPS V2 Reset"; }
        }

        public void SetupDialog()
        {
            if (Connected)
            {
                MessageBox.Show(
                    "Already connected. You may inspect settings or disconnect first to change the COM port.",
                    DriverDescription,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }

            using (var form = new SetupDialogForm())
            {
                form.ShowDialog();
            }
        }

        public ArrayList SupportedActions
        {
            get
            {
                return new ArrayList
                {
                    "Pulse",
                    "SoftReboot",
                    "Abort",
                    "GetStatus",
                    "GetGps",
                    "MountOnline",
                    "SmartPowerOn",
                    "SmartPowerOff",
                    "SyncMountWeather",
                    "SyncMountGps"
                };
            }
        }

        public string Action(string actionName, string actionParameters)
        {
            CheckConnected("Action");
            if (string.IsNullOrWhiteSpace(actionName))
            {
                throw new ASCOM.InvalidValueException("Action", "null/empty", "Supported action name");
            }

            switch (actionName.Trim().ToLowerInvariant())
            {
                case "pulse":
                    SharedHardware.TriggerPulse();
                    return "OK:PULSE";

                case "softreboot":
                    SharedHardware.TriggerSoftReboot();
                    return "OK:SOFTREBOOT";

                case "abort":
                    SharedHardware.TriggerAbort();
                    return "OK:ABORTED";

                case "getstatus":
                    DeviceStatus st = SharedHardware.GetStatus(forceRefresh: true);
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "STATE={0};RLY={1};REM_MS={2};ERR={3}",
                        st.State,
                        st.RelayClosed ? 1 : 0,
                        st.RemainingMs,
                        st.SafetyFault ? 1 : 0);

                case "getgps":
                    GpsReading g = SharedHardware.GetGps();
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "FIX={0};LAT={1:0.000000};LON={2:0.000000};ALT={3:0.0};SATS={4};HDOP={5:0.00};UTC={6}",
                        g.HasFix ? 1 : 0, g.LatitudeDeg, g.LongitudeDeg, g.AltitudeM, g.Satellites, g.Hdop, g.UtcIso);

                case "mountonline":
                    return SharedHardware.IsMountOnline(forceRefresh: true) ? "ONLINE" : "OFFLINE";

                case "smartpoweron":
                    return SharedHardware.TriggerSmartPower(turnOn: true);

                case "smartpoweroff":
                    return SharedHardware.TriggerSmartPower(turnOn: false);

                case "syncmountweather":
                    return SharedHardware.SyncWeatherToMountNow(null, actionParameters);

                case "syncmountgps":
                    return SharedHardware.SyncGpsToMountNow(null, actionParameters);

                default:
                    throw new ASCOM.ActionNotImplementedException(
                        "Action '" + actionName + "' is not implemented by " + DriverProgId);
            }
        }

        public void CommandBlind(string command, bool raw)
        {
            throw new ASCOM.MethodNotImplementedException("CommandBlind");
        }

        public bool CommandBool(string command, bool raw)
        {
            throw new ASCOM.MethodNotImplementedException("CommandBool");
        }

        public string CommandString(string command, bool raw)
        {
            throw new ASCOM.MethodNotImplementedException("CommandString");
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                try
                {
                    if (_connected)
                    {
                        _connected = false;
                        SharedHardware.Disconnect(_clientId);
                    }
                }
                catch
                {
                    // Suppress exceptions during COM teardown
                }
                finally
                {
                    ReleaseObject();
                    GC.SuppressFinalize(this);
                }
            }
        }

        #endregion

        #region ISwitchV2 Implementation

        public short MaxSwitch
        {
            get
            {
                CheckConnected("MaxSwitch");
                return SwitchCount;
            }
        }

        public string GetSwitchName(short id)
        {
            ValidateId("GetSwitchName", id);
            return SharedHardware.GetSwitchName(id);
        }

        public void SetSwitchName(short id, string name)
        {
            ValidateId("SetSwitchName", id);
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ASCOM.InvalidValueException("SetSwitchName", name ?? "null", "Non-empty switch name");
            }
            SharedHardware.SetSwitchName(id, name.Trim());
        }

        public string GetSwitchDescription(short id)
        {
            ValidateId("GetSwitchDescription", id);
            return SwitchDescriptions[id];
        }

        public bool CanWrite(short id)
        {
            ValidateId("CanWrite", id);
            return id != SwRelayState && id != SwMountOnline;
        }

        public bool GetSwitch(short id)
        {
            ValidateId("GetSwitch", id);
            if (id == SwMountOnline || id == SwSmartPower)
            {
                return SharedHardware.IsMountOnline();
            }

            DeviceStatus st = SharedHardware.GetStatus();

            switch (id)
            {
                case SwPowerPulse: return st.IsPulseActive;
                case SwSoftReboot: return st.IsSoftRebootActive;
                case SwRelayState: return st.RelayClosed;
                default:           return false;
            }
        }

        public void SetSwitch(short id, bool state)
        {
            ValidateWritable("SetSwitch", id);
            ExecuteSwitchBoolean(id, state);
        }

        public double MaxSwitchValue(short id)
        {
            ValidateId("MaxSwitchValue", id);
            return 1.0;
        }

        public double MinSwitchValue(short id)
        {
            ValidateId("MinSwitchValue", id);
            return 0.0;
        }

        public double SwitchStep(short id)
        {
            ValidateId("SwitchStep", id);
            return 1.0;
        }

        public double GetSwitchValue(short id)
        {
            ValidateId("GetSwitchValue", id);
            return GetSwitch(id) ? 1.0 : 0.0;
        }

        public void SetSwitchValue(short id, double value)
        {
            ValidateWritable("SetSwitchValue", id);
            ValidateValueRange("SetSwitchValue", id, value);
            ExecuteSwitchBoolean(id, value >= 0.5);
        }

        #endregion

        #region ISwitchV3 Asynchronous Extensions

        public bool CanAsync(short id)
        {
            ValidateId("CanAsync", id);
            return id != SwRelayState && id != SwMountOnline;
        }

        public void SetAsync(short id, bool state)
        {
            ValidateWritable("SetAsync", id);
            ExecuteSwitchBoolean(id, state);
        }

        public void SetAsyncValue(short id, double value)
        {
            ValidateWritable("SetAsyncValue", id);
            ValidateValueRange("SetAsyncValue", id, value);
            ExecuteSwitchBoolean(id, value >= 0.5);
        }

        public bool StateChangeComplete(short id)
        {
            ValidateId("StateChangeComplete", id);
            if (id == SwRelayState || id == SwMountOnline)
            {
                return true;
            }

            DeviceStatus st = SharedHardware.GetStatus(forceRefresh: true);
            switch (id)
            {
                case SwPowerPulse:
                case SwSmartPower: return !st.IsPulseActive;
                case SwSoftReboot: return !st.IsSoftRebootActive;
                default:           return true;
            }
        }

        public void CancelAsync(short id)
        {
            ValidateWritable("CancelAsync", id);
            SharedHardware.TriggerAbort();
        }

        #endregion

        #region Internal Helpers

        private void ExecuteSwitchBoolean(short id, bool state)
        {
            if (id == SwSmartPower)
            {
                SharedHardware.TriggerSmartPower(state);
                return;
            }

            if (!state)
            {
                // Setting raw momentary switches (0 or 1) to False acts as an immediate safe ABORT
                SharedHardware.TriggerAbort();
                return;
            }

            switch (id)
            {
                case SwPowerPulse:
                    SharedHardware.TriggerPulse();
                    break;
                case SwSoftReboot:
                    SharedHardware.TriggerSoftReboot();
                    break;
                default:
                    throw new ASCOM.InvalidValueException("Switch", id.ToString(CultureInfo.InvariantCulture), "0, 1, or 4");
            }
        }

        private void CheckConnected(string methodName)
        {
            if (!Connected)
            {
                throw new ASCOM.NotConnectedException(DriverProgId + " is not connected when calling " + methodName + ".");
            }
        }

        private void ValidateId(string methodName, short id)
        {
            CheckConnected(methodName);
            if (id < 0 || id >= SwitchCount)
            {
                throw new ASCOM.InvalidValueException(
                    methodName,
                    id.ToString(CultureInfo.InvariantCulture),
                    "0 to " + (SwitchCount - 1).ToString(CultureInfo.InvariantCulture));
            }
        }

        private void ValidateWritable(string methodName, short id)
        {
            ValidateId(methodName, id);
            if (id == SwRelayState || id == SwMountOnline)
            {
                throw new ASCOM.MethodNotImplementedException(
                    methodName + " is not supported on read-only switch " + id + ".");
            }
        }

        private static void ValidateValueRange(string methodName, short id, double value)
        {
            if (double.IsNaN(value) || value < 0.0 || value > 1.0)
            {
                throw new ASCOM.InvalidValueException(
                    methodName,
                    value.ToString(CultureInfo.InvariantCulture),
                    "0.0 to 1.0");
            }
        }

        #endregion
    }
}
#endif
