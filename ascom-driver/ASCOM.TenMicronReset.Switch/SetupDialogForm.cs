using System;
using System.Drawing;
using System.IO.Ports;
using System.Reflection;
using System.Windows.Forms;

namespace ASCOM.TenMicronReset
{
    public sealed class SetupDialogForm : Form
    {
        private const string AutoDetectItem = "Auto-Detect";

        // Dark observatory theme palette (matches MonitorDashboardForm)
        private static readonly Color BgCanvas = Color.FromArgb(15, 23, 42);       // #0F172A
        private static readonly Color BgCard = Color.FromArgb(30, 41, 59);         // #1E293B
        private static readonly Color BgInput = Color.FromArgb(15, 23, 42);        // #0F172A
        private static readonly Color BorderSubtle = Color.FromArgb(51, 65, 85);   // #334155
        private static readonly Color TextPrimary = Color.FromArgb(248, 250, 252); // #F8FAFC
        private static readonly Color TextMuted = Color.FromArgb(148, 163, 184);   // #94A3B8
        private static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);   // #38BDF8
        private static readonly Color AccentGreen = Color.FromArgb(74, 222, 128);  // #4ADE80
        private static readonly Color AccentAmber = Color.FromArgb(250, 204, 21);  // #FACC15
        private static readonly Color AccentRed = Color.FromArgb(248, 113, 113);   // #F87171

        private readonly ComboBox _cmbPort;
        private readonly Button _btnRefresh;
        private readonly Button _btnAutoDetect;
        private readonly NumericUpDown _numPulseMs;
        private readonly NumericUpDown _numSoftWaitMs;
        private readonly Button _btnSyncEeprom;

        // 10Micron Ethernet Direct Sync (TCP Port 3490 — N.I.N.A. safe)
        private readonly TextBox _txtMountIp;
        private readonly NumericUpDown _numMountPort;
        private readonly CheckBox _chkMountAutoSync;
        private readonly CheckBox _chkSkipWhileTracking;
        private readonly NumericUpDown _numSyncIntervalSec;
        private readonly Button _btnPushWeather;
        private readonly Button _btnPushGps;

        private readonly CheckBox _chkTrace;
        private readonly Button _btnStatus;
        private readonly Button _btnTestPulse;
        private readonly Button _btnAbort;
        private readonly Label _lblFeedback;
        private readonly Button _btnOk;
        private readonly Button _btnCancel;

        public SetupDialogForm()
        {
            Text = "AstroSense Box — ASCOM Settings (10Micron GM1000HPS V2)";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(492, 578);
            BackColor = BgCanvas;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(exePath))
                {
                    Icon = Icon.ExtractAssociatedIcon(exePath);
                }
            }
            catch { }

            int y = 12;

            var lblTitle = new Label
            {
                Text = "ASTROSENSE BOX — ASCOM SETTINGS",
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(16, y),
                Size = new Size(460, 22)
            };
            Controls.Add(lblTitle);
            y += 28;

            // 1. USB Serial Connection
            Panel grpConn = CreateSectionCard(14, y, 464, 68, "USB SERIAL CONNECTION (PRO MICRO — 115200 8N1)", AccentCyan);
            Controls.Add(grpConn);

            var lblPort = new Label { Text = "COM Port:", ForeColor = TextMuted, Location = new Point(12, 33), Size = new Size(72, 20) };
            _cmbPort = new ComboBox
            {
                Location = new Point(86, 30),
                Size = new Size(124, 24),
                DropDownStyle = ComboBoxStyle.DropDown,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat
            };
            _btnRefresh = CreateDarkButton("Refresh", 218, 29, 78, 26, Color.FromArgb(51, 65, 85), TextPrimary);
            _btnAutoDetect = CreateDarkButton("Auto-Detect", 304, 29, 146, 26, Color.FromArgb(2, 132, 199), Color.White);
            grpConn.Controls.AddRange(new Control[] { lblPort, _cmbPort, _btnRefresh, _btnAutoDetect });
            y += 76;

            // 2. Remote Switch Timings (Momentary Pulses Only)
            Panel grpTiming = CreateSectionCard(14, y, 464, 118, "10MICRON EXT. SWITCH MOMENTARY PULSE TIMINGS (ms)", AccentAmber);
            Controls.Add(grpTiming);

            _numPulseMs    = AddTimingRow(grpTiming, "Power Toggle Pulse (500-3500 ms):",    30, SharedHardware.MinPulseMs,    SharedHardware.MaxPulseMs,    100);
            _numSoftWaitMs = AddTimingRow(grpTiming, "Soft Reboot Wait (15000-90000 ms):",   58, SharedHardware.MinSoftWaitMs, SharedHardware.MaxSoftWaitMs, 1000);

            _btnSyncEeprom = CreateDarkButton("Write Timings to Device EEPROM", 232, 86, 218, 24, Color.FromArgb(51, 65, 85), TextPrimary);
            grpTiming.Controls.Add(_btnSyncEeprom);
            y += 126;

            // 3. Direct 10Micron Ethernet Auto-Sync
            Panel grpMount = CreateSectionCard(14, y, 464, 154, "10MICRON DIRECT ETHERNET SYNC (TCP PORT 3490 — N.I.N.A. SAFE)", AccentGreen);
            Controls.Add(grpMount);

            var lblIp = new Label { Text = "Mount IP:", ForeColor = TextMuted, Location = new Point(12, 32), Size = new Size(68, 20) };
            _txtMountIp = new TextBox
            {
                Location = new Point(82, 29),
                Size = new Size(164, 23),
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            var lblTcp = new Label { Text = "Port:", ForeColor = TextMuted, Location = new Point(256, 32), Size = new Size(36, 20) };
            _numMountPort = new NumericUpDown
            {
                Location = new Point(294, 29),
                Size = new Size(76, 23),
                Minimum = 1,
                Maximum = 65535,
                Value = 3490,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            _chkMountAutoSync = new CheckBox
            {
                Text = "Auto-sync Temp && Pressure to mount every",
                ForeColor = TextPrimary,
                Location = new Point(12, 60),
                Size = new Size(272, 22)
            };
            _numSyncIntervalSec = new NumericUpDown
            {
                Location = new Point(286, 59),
                Size = new Size(64, 23),
                Minimum = 15,
                Maximum = 600,
                Increment = 15,
                Value = 60,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            var lblSec = new Label { Text = "sec", ForeColor = TextMuted, Location = new Point(356, 62), Size = new Size(34, 20) };

            _chkSkipWhileTracking = new CheckBox
            {
                Text = "Skip auto-sync while mount is tracking (:Gstat# — safe for unguided subs)",
                ForeColor = TextMuted,
                Location = new Point(12, 86),
                Size = new Size(442, 22)
            };

            _btnPushWeather = CreateDarkButton("Push Weather Now", 12, 116, 212, 26, Color.FromArgb(21, 128, 61), Color.White);
            _btnPushGps     = CreateDarkButton("Sync GPS Site to Mount", 238, 116, 212, 26, Color.FromArgb(109, 40, 217), Color.White);
            grpMount.Controls.AddRange(new Control[]
            {
                lblIp, _txtMountIp, lblTcp, _numMountPort,
                _chkMountAutoSync, _numSyncIntervalSec, lblSec, _chkSkipWhileTracking,
                _btnPushWeather, _btnPushGps
            });
            y += 162;

            // 4. Bench Diagnostics
            Panel grpBench = CreateSectionCard(14, y, 464, 92, "BENCH DIAGNOSTICS && DIRECT CONTROL", Color.FromArgb(192, 132, 252));
            Controls.Add(grpBench);

            _btnStatus    = CreateDarkButton("Query Status/Env/GPS", 12, 28, 152, 26, Color.FromArgb(51, 65, 85), TextPrimary);
            _btnTestPulse = CreateDarkButton("Test Short Pulse",     172, 28, 136, 26, Color.FromArgb(180, 83, 9), Color.White);
            _btnAbort     = CreateDarkButton("ABORT (Open RLY)",     316, 28, 134, 26, Color.FromArgb(185, 28, 28), Color.White);
            _lblFeedback  = new Label
            {
                Text = "Ready. Connect USB controller and verify with Query Status.",
                Location = new Point(12, 62),
                Size = new Size(440, 22),
                ForeColor = TextMuted
            };
            grpBench.Controls.AddRange(new Control[] { _btnStatus, _btnTestPulse, _btnAbort, _lblFeedback });
            y += 102;

            // Footer
            _chkTrace = new CheckBox
            {
                Text = "Enable ASCOM Trace Logging",
                ForeColor = TextMuted,
                Location = new Point(16, y + 5),
                Size = new Size(220, 22)
            };
            _btnOk = CreateDarkButton("OK", 304, y, 82, 30, Color.FromArgb(2, 132, 199), Color.White);
            _btnOk.DialogResult = DialogResult.OK;
            _btnCancel = CreateDarkButton("Cancel", 394, y, 84, 30, Color.FromArgb(51, 65, 85), TextPrimary);
            _btnCancel.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { _chkTrace, _btnOk, _btnCancel });

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;

            // Wire Events
            _btnRefresh.Click += delegate { PopulatePorts(); };
            _btnAutoDetect.Click += OnAutoDetectClick;
            _btnSyncEeprom.Click += OnSyncEepromClick;
            _btnPushWeather.Click += OnPushWeatherClick;
            _btnPushGps.Click += OnPushGpsClick;
            _btnStatus.Click += OnQueryStatusClick;
            _btnTestPulse.Click += OnTestPulseClick;
            _btnAbort.Click += OnAbortClick;
            _btnOk.Click += OnOkClick;

            LoadCurrentSettings();
            Shown += delegate
            {
                TopMost = true;
                Activate();
                BringToFront();
                TopMost = false;
            };
        }

        private Panel CreateSectionCard(int x, int y, int width, int height, string heading, Color headingColor)
        {
            var panel = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(width, height),
                BackColor = BgCard
            };
            panel.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(BorderSubtle, 1))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
                }
            };
            panel.Controls.Add(new Label
            {
                Text = heading,
                UseMnemonic = true,
                Font = new Font("Consolas", 8.5F, FontStyle.Bold),
                ForeColor = headingColor,
                Location = new Point(12, 8),
                Size = new Size(width - 24, 16)
            });
            return panel;
        }

        private static Button CreateDarkButton(string text, int x, int y, int w, int h, Color bg, Color fg)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(71, 85, 105);
            btn.FlatAppearance.BorderSize = 1;
            return btn;
        }

        private static NumericUpDown AddTimingRow(Control parent, string label, int y, int min, int max, int increment)
        {
            var lbl = new Label
            {
                Text = label,
                ForeColor = TextPrimary,
                Location = new Point(12, y + 3),
                Size = new Size(286, 20)
            };
            var num = new NumericUpDown
            {
                Location = new Point(310, y),
                Size = new Size(140, 23),
                Minimum = min,
                Maximum = max,
                Increment = increment,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            parent.Controls.Add(lbl);
            parent.Controls.Add(num);
            return num;
        }

        private void PopulatePorts()
        {
            string current = _cmbPort.Text;
            _cmbPort.Items.Clear();
            _cmbPort.Items.Add(AutoDetectItem);
            string[] ports = SerialPort.GetPortNames();
            Array.Sort(ports, StringComparer.OrdinalIgnoreCase);
            _cmbPort.Items.AddRange(ports);
            if (!string.IsNullOrWhiteSpace(current))
            {
                _cmbPort.Text = current;
            }
            else
            {
                _cmbPort.SelectedIndex = 0;
            }
        }

        private void LoadCurrentSettings()
        {
            DriverSettings cfg = SharedHardware.Settings;
            PopulatePorts();
            if (!string.IsNullOrWhiteSpace(cfg.ComPort))
            {
                _cmbPort.Text = cfg.ComPort;
            }
            else
            {
                _cmbPort.SelectedIndex = 0;
            }

            _numPulseMs.Value         = cfg.PulseMs;
            _numSoftWaitMs.Value      = cfg.SoftWaitMs;
            _txtMountIp.Text          = cfg.MountIpAddress;
            _numMountPort.Value       = cfg.MountTcpPort;
            _chkMountAutoSync.Checked     = cfg.MountAutoSyncEnabled;
            _chkSkipWhileTracking.Checked = cfg.MountSkipSyncWhileTracking;
            _numSyncIntervalSec.Value     = cfg.MountSyncIntervalSec;
            _chkTrace.Checked         = cfg.TraceEnabled;
        }

        private string GetSelectedPortSetting()
        {
            string text = _cmbPort.Text.Trim();
            if (string.IsNullOrWhiteSpace(text) ||
                string.Equals(text, AutoDetectItem, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
            return text;
        }

        private string ResolveBenchPort()
        {
            string port = GetSelectedPortSetting();
            if (!string.IsNullOrEmpty(port)) return port;
            if (SharedHardware.IsHardwareConnected) return SharedHardware.ActiveComPortName;
            return SharedHardware.AutoDetectPort();
        }

        private DriverSettings GatherSettings()
        {
            DriverSettings current = SharedHardware.Settings;
            current.ComPort              = GetSelectedPortSetting();
            current.PulseMs              = (int)_numPulseMs.Value;
            current.SoftWaitMs           = (int)_numSoftWaitMs.Value;
            current.MountIpAddress       = _txtMountIp.Text.Trim();
            current.MountTcpPort         = (int)_numMountPort.Value;
            current.MountAutoSyncEnabled       = _chkMountAutoSync.Checked;
            current.MountSkipSyncWhileTracking = _chkSkipWhileTracking.Checked;
            current.MountSyncIntervalSec       = (int)_numSyncIntervalSec.Value;
            current.TraceEnabled         = _chkTrace.Checked;
            return current;
        }

        private void OnAutoDetectClick(object sender, EventArgs e)
        {
            SetFeedback("Scanning COM ports for AstroSense Box (10M-USB-RST)...", AccentCyan);
            Application.DoEvents();
            string found = SharedHardware.AutoDetectPort();
            PopulatePorts();
            if (!string.IsNullOrWhiteSpace(found))
            {
                _cmbPort.Text = found;
                SetFeedback("Detected AstroSense Box on " + found + ".", AccentGreen);
            }
            else
            {
                SetFeedback("No AstroSense Box found. Check USB-C cable & firmware.", AccentRed);
            }
        }

        private void OnSyncEepromClick(object sender, EventArgs e)
        {
            string port = ResolveBenchPort();
            if (string.IsNullOrWhiteSpace(port))
            {
                SetFeedback("Controller not found. Plug in USB or select a COM port.", AccentRed);
                return;
            }

            try
            {
                SharedHardware.SyncConfigToDeviceEeprom(port, GatherSettings());
                SetFeedback("Saved timing defaults to device EEPROM on " + port + ".", AccentGreen);
            }
            catch (Exception ex)
            {
                SetFeedback("EEPROM sync failed: " + ex.Message, AccentRed);
            }
        }

        private void OnPushWeatherClick(object sender, EventArgs e)
        {
            string ip = _txtMountIp.Text.Trim();
            if (string.IsNullOrWhiteSpace(ip))
            {
                SetFeedback("Enter your 10Micron GM1000HPS V2 IP address first.", AccentRed);
                return;
            }
            try
            {
                string res = SharedHardware.SyncWeatherToMountNow(GetSelectedPortSetting(), ip, (int)_numMountPort.Value);
                SetFeedback("Weather synced to " + ip + ".", AccentGreen);
                MessageBox.Show(res, "10Micron Refraction Sync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                SetFeedback("Weather sync failed: " + ex.Message, AccentRed);
            }
        }

        private void OnPushGpsClick(object sender, EventArgs e)
        {
            string ip = _txtMountIp.Text.Trim();
            if (string.IsNullOrWhiteSpace(ip))
            {
                SetFeedback("Enter your 10Micron GM1000HPS V2 IP address first.", AccentRed);
                return;
            }

            DialogResult confirm = MessageBox.Show(
                "Push GPS Latitude, Longitude, and Elevation to 10Micron mount at " + ip + ":" + (int)_numMountPort.Value + "?",
                "Confirm GPS Site Sync",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            try
            {
                string res = SharedHardware.SyncGpsToMountNow(GetSelectedPortSetting(), ip, (int)_numMountPort.Value);
                SetFeedback("GPS site synced to " + ip + ".", AccentGreen);
                MessageBox.Show(res, "10Micron GPS Site Sync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                SetFeedback("GPS sync failed: " + ex.Message, AccentRed);
            }
        }

        private void OnQueryStatusClick(object sender, EventArgs e)
        {
            string port = ResolveBenchPort();
            if (string.IsNullOrWhiteSpace(port))
            {
                SetFeedback("Controller not found. Plug in USB or select a COM port.", AccentRed);
                return;
            }

            try
            {
                string[] batch = SharedHardware.RunDirectBenchBatch(port, new[] { "ID?", "STAT?", "ENV?", "GPS?" });
                string id   = batch[0];
                string stat = batch[1];
                string env  = "\nWeather: " + (batch[2].StartsWith("OK:", StringComparison.OrdinalIgnoreCase) ? batch[2] : "N/A (" + batch[2] + ")");
                string gps  = "\nGPS: " + (batch[3].StartsWith("OK:", StringComparison.OrdinalIgnoreCase) ? batch[3] : "N/A (" + batch[3] + ")");
                SetFeedback(id + " | " + stat, AccentGreen);
                MessageBox.Show(id + "\n" + stat + env + gps, "AstroSense Box Live Telemetry", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                SetFeedback("Error: " + ex.Message, AccentRed);
            }
        }

        private void OnTestPulseClick(object sender, EventArgs e)
        {
            string port = ResolveBenchPort();
            if (string.IsNullOrWhiteSpace(port))
            {
                SetFeedback("Controller not found. Plug in USB or select a COM port.", AccentRed);
                return;
            }

            DialogResult confirm = MessageBox.Show(
                "Send a " + (int)_numPulseMs.Value + " ms relay pulse on " + port + "?\n\n" +
                "WARNING: If connected to a 10Micron GM1000HPS V2, this will toggle the mount power state!",
                "Confirm Test Pulse",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes) return;

            try
            {
                string resp = SharedHardware.RunDirectBenchCommand(port, "PULSE " + (int)_numPulseMs.Value);
                SetFeedback("Pulse triggered: " + resp, AccentGreen);
            }
            catch (Exception ex)
            {
                SetFeedback("Pulse failed: " + ex.Message, AccentRed);
            }
        }

        private void OnAbortClick(object sender, EventArgs e)
        {
            string port = ResolveBenchPort();
            if (string.IsNullOrWhiteSpace(port)) return;

            try
            {
                string resp = SharedHardware.RunDirectBenchCommand(port, "ABORT");
                SetFeedback("Abort sent: " + resp, AccentGreen);
            }
            catch (Exception ex)
            {
                SetFeedback("Abort failed: " + ex.Message, AccentRed);
            }
        }

        private void OnOkClick(object sender, EventArgs e)
        {
            SharedHardware.SaveProfile(GatherSettings());
            Close();
        }

        private void SetFeedback(string message, Color color)
        {
            _lblFeedback.Text = message;
            _lblFeedback.ForeColor = color;
        }
    }
}
