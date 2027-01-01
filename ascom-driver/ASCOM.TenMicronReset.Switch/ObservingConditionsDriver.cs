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
    /// ASCOM ObservingConditions Driver for the Bosch BME280 sensor attached to the
    /// 10Micron GM1000HPS V2 USB Reset Controller.
    /// Shares the single USB-C serial port concurrently with ASCOM.TenMicronReset.Switch!
    /// Implements IObservingConditionsV2 (Platform 7) / IObservingConditions (Platform 6).
    /// </summary>
    [Guid("A9E7D412-5C8B-4F31-9B10-10A1C0D00005")]
    [ProgId("ASCOM.TenMicronReset.ObservingConditions")]
    [ClassInterface(ClassInterfaceType.None)]
    [ComVisible(true)]
#if ASCOM_PLATFORM_7
    public sealed class ObservingConditions : ReferenceCountedObject, IObservingConditionsV2, IDisposable
#else
    public sealed class ObservingConditions : ReferenceCountedObject, IObservingConditions, IDisposable
#endif
    {
        public const string DriverProgId = "ASCOM.TenMicronReset.ObservingConditions";
        public const string DriverDescription = "AstroSense Box — Weather (BME280)";

        private readonly Guid _clientId = Guid.NewGuid();
        private readonly List<EnvironmentReading> _history = new List<EnvironmentReading>();
        private double _averagePeriodHours;
        private bool _connected;
        private bool _disposed;

        public ObservingConditions()
        {
            SharedHardware.Log("ObservingConditions", "Driver instance created (" + _clientId + ")");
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
                    // Prime initial sensor reading
                    try { SampleAndStore(true); } catch { }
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
                    try
                    {
                        EnvironmentReading env = SampleAndStore(false);
                        states.Add(new StateValue("Temperature", env.TemperatureC));
                        states.Add(new StateValue("Pressure", env.PressureHpa));
                        states.Add(new StateValue("Humidity", env.HumidityPct));
                        states.Add(new StateValue("DewPoint", env.DewPointC));
                        states.Add(new StateValue("TimeStamp", env.TimestampUtc));
                    }
                    catch
                    {
                        // Sensor temporarily unavailable; return empty state list per ASCOM spec
                    }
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
                return "ASCOM ObservingConditions Driver (Bosch BME280 Temperature, Pressure, Humidity, Dew Point) " +
                       "hosted by 10Micron GM1000HPS V2 USB Reset Controller. Firmware: " + SharedHardware.FirmwareVersion;
            }
        }

        public string DriverVersion
        {
            get { return "1.2"; }
        }

#if ASCOM_PLATFORM_7
        public short InterfaceVersion
        {
            get { return 2; }
        }
#else
        public short InterfaceVersion
        {
            get { return 1; }
        }
#endif

        public string Name
        {
            get { return "10Micron V2 Weather (BME280)"; }
        }

        public void SetupDialog()
        {
            using (var form = new SetupDialogForm())
            {
                form.ShowDialog();
            }
        }

        public ArrayList SupportedActions
        {
            get { return new ArrayList { "GetEnvironment", "GetGps", "SyncMountWeather", "SyncMountGps" }; }
        }

        public string Action(string actionName, string actionParameters)
        {
            CheckConnected("Action");
            if (string.Equals(actionName, "GetEnvironment", StringComparison.OrdinalIgnoreCase))
            {
                EnvironmentReading env = SampleAndStore(true);
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "TEMP={0:0.00};PRES={1:0.00};HUM={2:0.00};DEWP={3:0.00};SENS={4}",
                    env.TemperatureC, env.PressureHpa, env.HumidityPct, env.DewPointC, env.SensorModel);
            }
            if (string.Equals(actionName, "GetGps", StringComparison.OrdinalIgnoreCase))
            {
                GpsReading g = SharedHardware.GetGps();
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "FIX={0};LAT={1:0.000000};LON={2:0.000000};ALT={3:0.0};SATS={4};HDOP={5:0.00};UTC={6}",
                    g.HasFix ? 1 : 0, g.LatitudeDeg, g.LongitudeDeg, g.AltitudeM, g.Satellites, g.Hdop, g.UtcIso);
            }
            if (string.Equals(actionName, "SyncMountWeather", StringComparison.OrdinalIgnoreCase))
            {
                return SharedHardware.SyncWeatherToMountNow(null, actionParameters);
            }
            if (string.Equals(actionName, "SyncMountGps", StringComparison.OrdinalIgnoreCase))
            {
                return SharedHardware.SyncGpsToMountNow(null, actionParameters);
            }
            throw new ASCOM.ActionNotImplementedException("Action '" + actionName + "' is not implemented.");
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
                catch { }
                finally
                {
                    ReleaseObject();
                    GC.SuppressFinalize(this);
                }
            }
        }

        #endregion

        #region IObservingConditions Implementation

        public double AveragePeriod
        {
            get
            {
                CheckConnected("AveragePeriod");
                return _averagePeriodHours;
            }
            set
            {
                CheckConnected("AveragePeriod");
                if (double.IsNaN(value) || value < 0.0 || value > 1.0)
                {
                    throw new ASCOM.InvalidValueException(
                        "AveragePeriod",
                        value.ToString(CultureInfo.InvariantCulture),
                        "0.0 to 1.0 hours");
                }
                _averagePeriodHours = value;
            }
        }

        public double Temperature
        {
            get
            {
                CheckConnected("Temperature");
                return ComputeMetric(r => r.TemperatureC);
            }
        }

        /// <summary>Atmospheric barometric pressure at observatory altitude in hPa (= mbar).</summary>
        public double Pressure
        {
            get
            {
                CheckConnected("Pressure");
                return ComputeMetric(r => r.PressureHpa);
            }
        }

        /// <summary>Relative humidity in percent (0.0 to 100.0 %).</summary>
        public double Humidity
        {
            get
            {
                CheckConnected("Humidity");
                return ComputeMetric(r => r.HumidityPct);
            }
        }

        /// <summary>Calculated atmospheric dew point in degrees Celsius.</summary>
        public double DewPoint
        {
            get
            {
                CheckConnected("DewPoint");
                return ComputeMetric(r => r.DewPointC);
            }
        }

        // Unimplemented observatory sensors (strictly throw PropertyNotImplementedException per ASCOM spec)
        public double CloudCover     { get { throw new ASCOM.PropertyNotImplementedException("CloudCover", false); } }
        public double RainRate       { get { throw new ASCOM.PropertyNotImplementedException("RainRate", false); } }
        public double SkyBrightness  { get { throw new ASCOM.PropertyNotImplementedException("SkyBrightness", false); } }
        public double SkyQuality     { get { throw new ASCOM.PropertyNotImplementedException("SkyQuality", false); } }
        public double SkyTemperature { get { throw new ASCOM.PropertyNotImplementedException("SkyTemperature", false); } }
        public double StarFWHM       { get { throw new ASCOM.PropertyNotImplementedException("StarFWHM", false); } }
        public double WindDirection  { get { throw new ASCOM.PropertyNotImplementedException("WindDirection", false); } }
        public double WindGust       { get { throw new ASCOM.PropertyNotImplementedException("WindGust", false); } }
        public double WindSpeed      { get { throw new ASCOM.PropertyNotImplementedException("WindSpeed", false); } }

        public void Refresh()
        {
            CheckConnected("Refresh");
            SampleAndStore(true);
        }

        public string SensorDescription(string propertyName)
        {
            CheckConnected("SensorDescription");
            if (string.IsNullOrWhiteSpace(propertyName))
            {
                return "Bosch BME280 I2C Atmospheric Sensor (Temperature, Pressure, Humidity, Dew Point)";
            }

            switch (propertyName.Trim().ToLowerInvariant())
            {
                case "temperature":
                    return "Bosch BME280 ambient temperature sensor (deg C)";
                case "pressure":
                    return "Bosch BME280 barometric atmospheric pressure sensor (hPa)";
                case "humidity":
                    return "Bosch BME280 relative humidity sensor (% RH)";
                case "dewpoint":
                    return "Calculated dew point from BME280 temperature & humidity (deg C)";
                case "cloudcover":
                case "rainrate":
                case "skybrightness":
                case "skyquality":
                case "skytemperature":
                case "starfwhm":
                case "winddirection":
                case "windgust":
                case "windspeed":
                    throw new ASCOM.MethodNotImplementedException("SensorDescription(" + propertyName + ")");
                default:
                    throw new ASCOM.InvalidValueException("SensorDescription", propertyName, "Valid IObservingConditions property name");
            }
        }

        public double TimeSinceLastUpdate(string propertyName)
        {
            CheckConnected("TimeSinceLastUpdate");
            string key = (propertyName ?? string.Empty).Trim().ToLowerInvariant();
            switch (key)
            {
                case "":
                case "temperature":
                case "pressure":
                case "humidity":
                case "dewpoint":
                    EnvironmentReading latest = SharedHardware.TryGetCachedEnvironment();
                    if (latest == null)
                    {
                        latest = SampleAndStore(false);
                    }
                    double elapsedSec = (DateTime.UtcNow - latest.TimestampUtc).TotalSeconds + (latest.SensorAgeMs / 1000.0);
                    return elapsedSec < 0.0 ? 0.0 : elapsedSec;

                case "cloudcover":
                case "rainrate":
                case "skybrightness":
                case "skyquality":
                case "skytemperature":
                case "starfwhm":
                case "winddirection":
                case "windgust":
                case "windspeed":
                    throw new ASCOM.MethodNotImplementedException("TimeSinceLastUpdate(" + propertyName + ")");

                default:
                    throw new ASCOM.InvalidValueException("TimeSinceLastUpdate", propertyName, "Valid IObservingConditions property name");
            }
        }

        #endregion

        #region Internal Helpers

        private EnvironmentReading SampleAndStore(bool forceRefresh)
        {
            EnvironmentReading env = SharedHardware.GetEnvironment(forceRefresh);
            lock (_history)
            {
                if (_history.Count == 0 || _history[_history.Count - 1].TimestampUtc != env.TimestampUtc)
                {
                    _history.Add(env);
                    DateTime cutoff = DateTime.UtcNow.AddHours(-1.0);
                    _history.RemoveAll(r => r.TimestampUtc < cutoff);
                }
            }
            return env;
        }

        private double ComputeMetric(Func<EnvironmentReading, double> selector)
        {
            EnvironmentReading latest = SampleAndStore(false);
            if (_averagePeriodHours <= 0.0)
            {
                return selector(latest);
            }

            DateTime cutoff = DateTime.UtcNow.AddHours(-_averagePeriodHours);
            double sum = 0.0;
            int count = 0;
            lock (_history)
            {
                for (int i = 0; i < _history.Count; i++)
                {
                    if (_history[i].TimestampUtc >= cutoff)
                    {
                        sum += selector(_history[i]);
                        count++;
                    }
                }
            }
            return count > 0 ? (sum / count) : selector(latest);
        }

        private void CheckConnected(string methodName)
        {
            if (!Connected)
            {
                throw new ASCOM.NotConnectedException(DriverProgId + " is not connected when calling " + methodName + ".");
            }
        }

        #endregion
    }
}
#endif
