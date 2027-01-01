using System;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace ASCOM.TenMicronReset
{
    /// <summary>
    /// Direct 10Micron GM1000HPS V2 LX200 TCP/IP client (default port 3490).
    /// Pushes live BME280 refraction Temperature (:SRTMP) and Pressure (:SRPRS),
    /// plus on-demand GPS Site Latitude (:St), Longitude (:Sg), and Elevation (:Sev)
    /// over your existing galvanically isolated Ethernet LAN connection.
    /// </summary>
    internal static class TenMicronMountSync
    {
        private const int ConnectTimeoutMs = 2000;
        private const int IoTimeoutMs = 2000;

        /// <summary>
        /// Lightweight non-intrusive probe to check if the 10Micron mount is powered ON
        /// and answering on TCP:3490 (safe alongside N.I.N.A.'s Telescope driver).
        /// </summary>
        public static bool ProbeMountOnline(string host, int port, int timeoutMs = 1200)
        {
            if (string.IsNullOrWhiteSpace(host) || port < 1 || port > 65535)
            {
                return false;
            }

            try
            {
                using (TcpClient client = ConnectWithTimeout(host, port, timeoutMs))
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = timeoutMs;
                    stream.WriteTimeout = timeoutMs;
                    string reply = SendExpectHash(stream, ":GRTMP#");
                    return !string.IsNullOrWhiteSpace(reply);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Queries 10Micron mount operational state (:Gstat#):
        ///   0 = Tracking, 9 = Tracking outside limits, 10 = Satellite tracking.
        /// </summary>
        private static bool IsMountTrackingStatus(string gstatReply, out int statusCode)
        {
            statusCode = -1;
            if (!int.TryParse((gstatReply ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out statusCode))
            {
                return false;
            }
            return statusCode == 0 || statusCode == 9 || statusCode == 10;
        }

        public static string PushWeather(string host, int port, EnvironmentReading env, bool skipIfTracking = false)
        {
            if (string.IsNullOrWhiteSpace(host))
                throw new ArgumentException("10Micron mount IP address is empty.");
            if (env == null)
                throw new ArgumentNullException("env");

            // 10Micron Command Protocol:
            //   :SRTMPsTTT.T#  (Temperature in deg C, signed, e.g. :SRTMP+012.3# or :SRTMP-004.5#)
            //   :SRPRSPPPP.P#  (Pressure in hPa, e.g. :SRPRS1013.2#)
            double tempRounded = Math.Round(env.TemperatureC, 1, MidpointRounding.AwayFromZero);
            if (tempRounded == 0.0) tempRounded = 0.0; // Avoid "-000.0" for tiny negative values
            string tempSign = tempRounded >= 0.0 ? "+" : "-";
            string cmdTemp = string.Format(
                CultureInfo.InvariantCulture,
                ":SRTMP{0}{1:000.0}#",
                tempSign,
                Math.Abs(tempRounded));

            string cmdPres = string.Format(
                CultureInfo.InvariantCulture,
                ":SRPRS{0:0000.0}#",
                Math.Max(500.0, Math.Min(1200.0, env.PressureHpa)));

            using (TcpClient client = ConnectWithTimeout(host, port))
            using (NetworkStream stream = client.GetStream())
            {
                stream.ReadTimeout = IoTimeoutMs;
                stream.WriteTimeout = IoTimeoutMs;

                if (skipIfTracking)
                {
                    string gstat = SendExpectHash(stream, ":Gstat#");
                    int code;
                    if (IsMountTrackingStatus(gstat, out code))
                    {
                        string deferMsg = string.Format(
                            CultureInfo.InvariantCulture,
                            "Deferred: mount {0}:{1} is tracking (:Gstat#={2}) — refraction sync paused",
                            host, port, code);
                        SharedHardware.Log("MountSync", deferMsg);
                        return deferMsg;
                    }
                }

                string rT = SendExpectSingleChar(stream, cmdTemp);
                string rP = SendExpectSingleChar(stream, cmdPres);

                // Read back active refraction registers to confirm mount accepted them
                string readT = SendExpectHash(stream, ":GRTMP#");
                string readP = SendExpectHash(stream, ":GRPRS#");

                string summary = string.Format(
                    CultureInfo.InvariantCulture,
                    "Mount {0}:{1} updated -> Temp={2}C (ack={3}, mount={4}), Pres={5}hPa (ack={6}, mount={7})",
                    host, port,
                    tempRounded.ToString("0.0", CultureInfo.InvariantCulture), rT, readT,
                    env.PressureHpa.ToString("0.0", CultureInfo.InvariantCulture), rP, readP);

                if (rT != "1" || rP != "1")
                {
                    SharedHardware.Log("MountSync", "REJECTED: " + summary);
                    throw new InvalidOperationException("10Micron mount rejected weather update: " + summary);
                }

                SharedHardware.Log("MountSync", summary);
                return summary;
            }
        }

        public static string PushGpsSite(string host, int port, GpsReading gps)
        {
            if (string.IsNullOrWhiteSpace(host))
                throw new ArgumentException("10Micron mount IP address is empty.");
            if (gps == null || !gps.HasFix)
                throw new InvalidOperationException("GPS does not have a valid satellite fix yet.");

            // 10Micron LX200 Site Coordinate Conventions:
            //   Latitude  (:StsDD*MM:SS#)  : '+' = North, '-' = South
            //   Longitude (:SgsDDD*MM:SS#) : '+' = West,  '-' = East  (OPPOSITE of GPS sign!)
            //   Elevation (:SevsXXXX.X#)   : meters above sea level
            string cmdLat = ":St" + FormatDms(gps.LatitudeDeg, twoDigitDeg: true) + "#";
            string cmdLon = ":Sg" + FormatDms(-gps.LongitudeDeg, twoDigitDeg: false) + "#";
            double altRounded = Math.Round(gps.AltitudeM, 1, MidpointRounding.AwayFromZero);
            if (altRounded == 0.0) altRounded = 0.0; // Avoid "-0000.0" near sea level
            string altSign = altRounded >= 0.0 ? "+" : "-";
            string cmdAlt = string.Format(
                CultureInfo.InvariantCulture,
                ":Sev{0}{1:0000.0}#",
                altSign,
                Math.Abs(altRounded));

            using (TcpClient client = ConnectWithTimeout(host, port))
            using (NetworkStream stream = client.GetStream())
            {
                stream.ReadTimeout = IoTimeoutMs;
                stream.WriteTimeout = IoTimeoutMs;

                // Enable 10Micron ultra-precision LX200 format (:U2#) for arcsecond-level coordinates
                SendNoReply(stream, ":U2#");

                string rLat = SendExpectSingleChar(stream, cmdLat);
                string rLon = SendExpectSingleChar(stream, cmdLon);
                string rAlt = SendExpectSingleChar(stream, cmdAlt);

                string readLat = SendExpectHash(stream, ":Gt#");
                string readLon = SendExpectHash(stream, ":Gg#");
                string readAlt = SendExpectHash(stream, ":Gev#");

                string summary = string.Format(
                    CultureInfo.InvariantCulture,
                    "Mount {0}:{1} GPS site synced -> Lat={2} (ack={3}), Lon={4} (ack={5}), Alt={6}m (ack={7})",
                    host, port, readLat, rLat, readLon, rLon, readAlt, rAlt);

                if (rLat != "1" || rLon != "1" || rAlt != "1")
                {
                    SharedHardware.Log("MountSync", "REJECTED: " + summary);
                    throw new InvalidOperationException("10Micron mount rejected GPS site update: " + summary);
                }

                SharedHardware.Log("MountSync", summary);
                return summary;
            }
        }

        private static string FormatDms(double signedDeg, bool twoDigitDeg)
        {
            string sign = signedDeg >= 0.0 ? "+" : "-";
            double abs = Math.Abs(signedDeg);
            int d = (int)Math.Floor(abs);
            double remMin = (abs - d) * 60.0;
            int m = (int)Math.Floor(remMin);
            int s = (int)Math.Round((remMin - m) * 60.0);
            if (s >= 60) { s = 0; m++; }
            if (m >= 60) { m = 0; d++; }

            return twoDigitDeg
                ? string.Format(CultureInfo.InvariantCulture, "{0}{1:00}*{2:00}:{3:00}", sign, d, m, s)
                : string.Format(CultureInfo.InvariantCulture, "{0}{1:000}*{2:00}:{3:00}", sign, d, m, s);
        }

        private static TcpClient ConnectWithTimeout(string host, int port, int timeoutMs = ConnectTimeoutMs)
        {
            var client = new TcpClient();
            IAsyncResult ar = client.BeginConnect(host.Trim(), port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false))
            {
                try { client.Close(); } catch { }
                throw new TimeoutException("Timed out connecting to 10Micron mount at " + host + ":" + port);
            }
            client.EndConnect(ar);
            return client;
        }

        private static void SendNoReply(NetworkStream stream, string command)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(command);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        private static string SendExpectSingleChar(NetworkStream stream, string command)
        {
            SendNoReply(stream, command);
            int b = stream.ReadByte();
            if (b < 0) throw new IOException("10Micron mount closed connection on " + command);
            return ((char)b).ToString();
        }

        private static string SendExpectHash(NetworkStream stream, string command)
        {
            SendNoReply(stream, command);
            var sb = new StringBuilder();
            while (sb.Length < 64)
            {
                int b = stream.ReadByte();
                if (b < 0) break;
                char c = (char)b;
                if (c == '#') break;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }
    }
}
