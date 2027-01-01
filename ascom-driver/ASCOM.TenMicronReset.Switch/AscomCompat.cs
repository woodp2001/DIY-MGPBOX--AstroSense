#if STANDALONE_NO_ASCOM
using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ASCOM
{
    public class DriverException : Exception
    {
        public DriverException(string message) : base(message) { }
        public DriverException(string message, Exception inner) : base(message, inner) { }
    }

    public class NotConnectedException : DriverException
    {
        public NotConnectedException(string message) : base(message) { }
    }

    public class InvalidValueException : DriverException
    {
        public InvalidValueException(string message) : base(message) { }
        public InvalidValueException(string method, string value, string range)
            : base(method + ": invalid value '" + value + "' (expected " + range + ")") { }
    }
}

namespace ASCOM.Utilities
{
    /// <summary>
    /// Zero-dependency trace logger used when running on Windows PCs without ASCOM Platform installed.
    /// Writes daily log files under %USERPROFILE%\Documents\AstroSenseBox\Logs\.
    /// </summary>
    public sealed class TraceLogger : IDisposable
    {
        private readonly string _name;
        private readonly object _logLock = new object();

        public bool Enabled { get; set; }

        public TraceLogger(string logFilePath, string logFileType)
        {
            _name = string.IsNullOrWhiteSpace(logFileType) ? "AstroSenseBox" : logFileType;
        }

        public void LogMessage(string category, string message)
        {
            if (!Enabled) return;
            try
            {
                lock (_logLock)
                {
                    string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    string dir = Path.Combine(docs, "AstroSenseBox", "Logs");
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, _name + "-" + DateTime.Now.ToString("yyyy-MM-dd") + ".txt");
                    string line = DateTime.Now.ToString("HH:mm:ss.fff") + " [" + category + "] " + message + Environment.NewLine;
                    File.AppendAllText(file, line, Encoding.UTF8);
                }
            }
            catch
            {
                // Logging must never disrupt hardware control
            }
        }

        public void Dispose() { }
    }

    /// <summary>
    /// Zero-dependency per-user settings store (HKCU\Software\AstroSenseBox\Profile\)
    /// used when running on Windows PCs without ASCOM Platform installed (requires zero Admin rights).
    /// </summary>
    public sealed class Profile : IDisposable
    {
        private const string BaseRegPath = @"Software\AstroSenseBox\Profile";

        public string DeviceType { get; set; }

        private string GetKeyPath(string driverId)
        {
            string dev = string.IsNullOrWhiteSpace(DeviceType) ? "Switch" : DeviceType.Trim();
            return BaseRegPath + "\\" + dev + "\\" + driverId;
        }

        public bool IsRegistered(string driverId)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(GetKeyPath(driverId), false))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public void Register(string driverId, string description)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(GetKeyPath(driverId)))
                {
                    if (key != null) key.SetValue(null, description ?? string.Empty);
                }
            }
            catch { }
        }

        public string GetValue(string driverId, string name, string subKey, string defaultValue)
        {
            try
            {
                string path = GetKeyPath(driverId);
                if (!string.IsNullOrEmpty(subKey)) path += "\\" + subKey;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path, false))
                {
                    if (key == null) return defaultValue;
                    object val = key.GetValue(name, defaultValue);
                    return val != null ? val.ToString() : defaultValue;
                }
            }
            catch
            {
                return defaultValue;
            }
        }

        public void WriteValue(string driverId, string name, string value)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(GetKeyPath(driverId)))
                {
                    if (key != null) key.SetValue(name, value ?? string.Empty);
                }
            }
            catch { }
        }

        public void Dispose() { }
    }
}

namespace ASCOM.TenMicronReset
{
    /// <summary>
    /// Shared identifiers when compiled in Standalone Windows Mode (without ASCOM Platform DLLs).
    /// </summary>
    public static class Switch
    {
        public const string DriverProgId = "ASCOM.TenMicronReset.Switch";
        public const string DriverDescription = "AstroSense Box — 10Micron Switch";
    }
}
#endif
