using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO.Ports;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace ASCOM.TenMicronReset
{
    /// <summary>
    /// Live observatory monitor and mount reboot control dashboard for
    /// AstroSense Box (10Micron GM1000HPS V2 Relay + BME280 + GPS + TCP 3490 Sync).
    /// Shares the single SharedHardware COM port cleanly with N.I.N.A. (ASCOM Switch + ObservingConditions).
    /// </summary>
    public sealed class MonitorDashboardForm : Form
    {
        private struct TrendSample
        {
            public DateTime TimestampUtc;
            public double TempC;
            public double DewSpreadC;
            public double PressureHpa;
        }

        private sealed class BufferedPanel : Panel
        {
            public BufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        private const string AutoDetectLabel = "Auto-Detect (Recommended)";
        private const int MaxTrendHistoryHours = 6;
        private const int MinTrendSampleIntervalSec = 15;

        // Observatory dark palette
        private static readonly Color BgCanvas = Color.FromArgb(15, 23, 42);      // #0F172A
        private static readonly Color BgCard = Color.FromArgb(30, 41, 59);        // #1E293B
        private static readonly Color BgCardInner = Color.FromArgb(15, 23, 42);   // #0F172A
        private static readonly Color BorderSubtle = Color.FromArgb(51, 65, 85);  // #334155
        private static readonly Color TextPrimary = Color.FromArgb(248, 250, 252);// #F8FAFC
        private static readonly Color TextMuted = Color.FromArgb(148, 163, 184);  // #94A3B8
        private static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);  // #38BDF8
        private static readonly Color AccentTeal = Color.FromArgb(45, 212, 191);  // #2DD4BF
        private static readonly Color AccentGreen = Color.FromArgb(74, 222, 128); // #4ADE80
        private static readonly Color AccentAmber = Color.FromArgb(250, 204, 21); // #FACC15
        private static readonly Color AccentRed = Color.FromArgb(248, 113, 113);  // #F87171
        private static readonly Color AccentPurple = Color.FromArgb(192, 132, 252);// #C084FC

        private readonly Guid _dashboardClientId = Guid.NewGuid();
        private readonly bool _hideOnClose;
        private bool _allowExit;
        private bool _dashboardConnected;
        private bool _hasValidGpsFix;
        private int _pollInProgress;
        private int _mountProbeInProgress;
        private int _actionInProgress;
        private int _pollCycleCount;
        private int _activeSeqTotalMs;
        private bool _useFahrenheit;
        private int _trendWindowHours = 2;
        private EnvironmentReading _lastEnv;
        private DateTime _lastTrendRecordUtc = DateTime.MinValue;
        private readonly List<TrendSample> _trendHistory = new List<TrendSample>();

        // Top connection bar
        private readonly Label _lblConnBadge;
        private readonly ComboBox _cmbComPort;
        private readonly Button _btnRefreshPorts;
        private readonly Button _btnConnect;
        private readonly Button _btnUnitToggle;
        private readonly Button _btnSettings;

        // Weather readout tiles
        private readonly Label _lblTempVal;
        private readonly Label _lblTempSub;
        private readonly Label _lblHumVal;
        private readonly Label _lblHumSub;
        private readonly Label _lblPresVal;
        private readonly Label _lblPresSub;
        private readonly Label _lblDewVal;
        private readonly Label _lblDewSub;

        // Rolling live telemetry trend graphs (2h / 4h / 6h)
        private readonly BufferedPanel _trendCanvas;
        private readonly Button _btnWin2h;
        private readonly Button _btnWin4h;
        private readonly Button _btnWin6h;

        // GPS readout panel
        private readonly Label _lblGpsBadge;
        private readonly Label _lblGpsLat;
        private readonly Label _lblGpsLon;
        private readonly Label _lblGpsAlt;
        private readonly Label _lblGpsSats;
        private readonly Label _lblGpsHdop;
        private readonly Label _lblGpsUtc;

        // Mount Power & Reboot panel
        private readonly Label _lblRelayState;
        private readonly Label _lblFsmState;
        private readonly Label _lblRemaining;
        private readonly ProgressBar _prgSequence;
        private readonly Button _btnSmartOn;
        private readonly Button _btnSmartOff;
        private readonly Button _btnSoftReboot;
        private readonly Button _btnPowerPulse;
        private readonly Button _btnAbort;

        // Mount Ethernet sync panel
        private readonly Label _lblMountOnlineBadge;
        private readonly Label _lblMountTarget;
        private readonly Label _lblMountSyncStatus;
        private readonly Button _btnPushWeather;
        private readonly Button _btnPushGps;

        // Footer status
        private readonly Label _lblFooterStatus;

        private readonly System.Windows.Forms.Timer _pollTimer;

        public MonitorDashboardForm(bool hideOnClose)
        {
            _hideOnClose = hideOnClose;

            Text = "AstroSense Box — Live Monitor & Control (10Micron GM1000HPS V2)";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(780, 762);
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

            // =================================================================
            // 1. HEADER & COM PORT CONNECTION BAR
            // =================================================================
            Panel pnlHeader = CreateCardPanel(14, 12, 752, 82);
            Controls.Add(pnlHeader);

            var lblTitle = new Label
            {
                Text = "ASTROSENSE BOX — LIVE MONITOR && CONTROL",
                UseMnemonic = true,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(14, 10),
                Size = new Size(430, 22)
            };
            pnlHeader.Controls.Add(lblTitle);

            _lblConnBadge = new Label
            {
                Text = "DISCONNECTED",
                Font = new Font("Consolas", 9F, FontStyle.Bold),
                ForeColor = TextMuted,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(448, 10),
                Size = new Size(290, 22)
            };
            pnlHeader.Controls.Add(_lblConnBadge);

            var lblPort = new Label
            {
                Text = "COM Port:",
                ForeColor = TextMuted,
                Location = new Point(14, 46),
                Size = new Size(68, 22),
                TextAlign = ContentAlignment.MiddleLeft
            };
            pnlHeader.Controls.Add(lblPort);

            _cmbComPort = new ComboBox
            {
                Location = new Point(84, 44),
                Size = new Size(216, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgCardInner,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat
            };
            pnlHeader.Controls.Add(_cmbComPort);

            _btnRefreshPorts = CreateStyledButton("Refresh", 308, 42, 74, 28, Color.FromArgb(51, 65, 85), TextPrimary);
            _btnConnect = CreateStyledButton("Connect", 390, 42, 114, 28, Color.FromArgb(2, 132, 199), Color.White);
            _btnUnitToggle = CreateStyledButton("Units: °C", 548, 42, 82, 28, Color.FromArgb(30, 58, 138), AccentCyan);
            _btnSettings = CreateStyledButton("Settings...", 638, 42, 100, 28, Color.FromArgb(51, 65, 85), TextPrimary);

            pnlHeader.Controls.AddRange(new Control[] { _btnRefreshPorts, _btnConnect, _btnUnitToggle, _btnSettings });

            // =================================================================
            // 2. LIVE WEATHER READOUTS (BOSCH BME280 — 4 TELEMETRY TILES)
            // =================================================================
            int tileY = 104;
            int tileW = 179;
            int tileH = 114;
            int tileGap = 12;

            Panel tileTemp = CreateMetricTile(14, tileY, tileW, tileH, "TEMPERATURE", AccentCyan, out _lblTempVal, out _lblTempSub);
            Panel tileHum  = CreateMetricTile(14 + (tileW + tileGap) * 1, tileY, tileW, tileH, "HUMIDITY", AccentTeal, out _lblHumVal, out _lblHumSub);
            Panel tilePres = CreateMetricTile(14 + (tileW + tileGap) * 2, tileY, tileW, tileH, "PRESSURE", AccentAmber, out _lblPresVal, out _lblPresSub);
            Panel tileDew  = CreateMetricTile(14 + (tileW + tileGap) * 3, tileY, tileW, tileH, "DEW POINT", AccentPurple, out _lblDewVal, out _lblDewSub);
            Controls.AddRange(new Control[] { tileTemp, tileHum, tilePres, tileDew });

            // =================================================================
            // 2B. LIVE TELEMETRY TREND SPARKLINES (2h / 4h / 6h ROLLING WINDOW)
            // =================================================================
            Panel pnlTrends = CreateCardPanel(14, 226, 752, 108);
            Controls.Add(pnlTrends);

            pnlTrends.Controls.Add(new Label
            {
                Text = "LIVE TELEMETRY TRENDS (TEMP · DEW SPREAD · PRESSURE)",
                Font = new Font("Consolas", 9F, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 8),
                Size = new Size(440, 18)
            });

            _btnWin2h = CreateStyledButton("2h", 614, 6, 38, 21, Color.FromArgb(2, 132, 199), Color.White);
            _btnWin4h = CreateStyledButton("4h", 656, 6, 38, 21, Color.FromArgb(51, 65, 85), TextPrimary);
            _btnWin6h = CreateStyledButton("6h", 698, 6, 38, 21, Color.FromArgb(51, 65, 85), TextPrimary);
            _btnWin2h.Font = new Font("Consolas", 8F, FontStyle.Bold);
            _btnWin4h.Font = new Font("Consolas", 8F, FontStyle.Bold);
            _btnWin6h.Font = new Font("Consolas", 8F, FontStyle.Bold);
            pnlTrends.Controls.AddRange(new Control[] { _btnWin2h, _btnWin4h, _btnWin6h });

            _trendCanvas = new BufferedPanel
            {
                Location = new Point(12, 30),
                Size = new Size(728, 70),
                BackColor = BgCardInner
            };
            _trendCanvas.Paint += OnTrendCanvasPaint;
            pnlTrends.Controls.Add(_trendCanvas);

            // =================================================================
            // 3. LIVE GPS TELEMETRY PANEL
            // =================================================================
            Panel pnlGps = CreateCardPanel(14, 344, 752, 112);
            Controls.Add(pnlGps);

            pnlGps.Controls.Add(new Label
            {
                Text = "GPS RECEIVER (NMEA 0183)",
                Font = new Font("Consolas", 9.5F, FontStyle.Bold),
                ForeColor = AccentPurple,
                Location = new Point(14, 10),
                Size = new Size(260, 20)
            });

            _lblGpsBadge = new Label
            {
                Text = "NO DATA",
                Font = new Font("Consolas", 9F, FontStyle.Bold),
                ForeColor = TextMuted,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(510, 10),
                Size = new Size(228, 20)
            };
            pnlGps.Controls.Add(_lblGpsBadge);

            _lblGpsLat  = AddGpsField(pnlGps, "LATITUDE",   14, 38, 232);
            _lblGpsLon  = AddGpsField(pnlGps, "LONGITUDE", 260, 38, 232);
            _lblGpsAlt  = AddGpsField(pnlGps, "ELEVATION", 506, 38, 232);

            _lblGpsSats = AddGpsField(pnlGps, "SATELLITES", 14, 74, 160);
            _lblGpsHdop = AddGpsField(pnlGps, "HDOP",      192, 74, 150);
            _lblGpsUtc  = AddGpsField(pnlGps, "UTC TIME",  360, 74, 378);

            // =================================================================
            // 4. 10MICRON MOUNT POWER & REBOOT CONTROL PANEL
            // =================================================================
            Panel pnlPower = CreateCardPanel(14, 466, 752, 142);
            Controls.Add(pnlPower);

            pnlPower.Controls.Add(new Label
            {
                Text = "10MICRON EXT. SWITCH — MOUNT POWER && REBOOT CONTROL",
                UseMnemonic = true,
                Font = new Font("Consolas", 9.5F, FontStyle.Bold),
                ForeColor = AccentAmber,
                Location = new Point(14, 10),
                Size = new Size(460, 20)
            });

            _lblRelayState = new Label
            {
                Text = "RELAY: --",
                Font = new Font("Consolas", 9.5F, FontStyle.Bold),
                ForeColor = TextMuted,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(490, 10),
                Size = new Size(248, 20)
            };
            pnlPower.Controls.Add(_lblRelayState);

            _lblFsmState = new Label
            {
                Text = "Controller State: Disconnected",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                ForeColor = TextPrimary,
                Location = new Point(14, 36),
                Size = new Size(420, 20)
            };
            pnlPower.Controls.Add(_lblFsmState);

            _lblRemaining = new Label
            {
                Text = "",
                Font = new Font("Consolas", 9.5F, FontStyle.Bold),
                ForeColor = AccentCyan,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(450, 36),
                Size = new Size(288, 20)
            };
            pnlPower.Controls.Add(_lblRemaining);

            _prgSequence = new ProgressBar
            {
                Location = new Point(14, 60),
                Size = new Size(724, 10),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            pnlPower.Controls.Add(_prgSequence);

            int btnY = 82;
            int btnH = 44;
            _btnSmartOn    = CreateStyledButton("Smart ON\r\n(If Offline)",   14,  btnY, 116, btnH, Color.FromArgb(21, 128, 61), Color.White);
            _btnSmartOff   = CreateStyledButton("Smart OFF\r\n(If Online)",   138, btnY, 116, btnH, Color.FromArgb(51, 65, 85), TextPrimary);
            _btnPowerPulse = CreateStyledButton("Raw Pulse\r\n(Toggle)",      262, btnY, 152, btnH, Color.FromArgb(2, 132, 199), Color.White);
            _btnSoftReboot = CreateStyledButton("Reboot Mount\r\n(Soft Cycle)", 422, btnY, 160, btnH, Color.FromArgb(71, 85, 105), TextPrimary);
            _btnAbort      = CreateStyledButton("ABORT\r\nOPEN RELAY",        590, btnY, 148, btnH, Color.FromArgb(185, 28, 28), Color.White);
            pnlPower.Controls.AddRange(new Control[] { _btnSmartOn, _btnSmartOff, _btnPowerPulse, _btnSoftReboot, _btnAbort });

            // =================================================================
            // 5. 10MICRON DIRECT ETHERNET SYNC PANEL (TCP PORT 3490)
            // =================================================================
            Panel pnlMount = CreateCardPanel(14, 618, 752, 106);
            Controls.Add(pnlMount);

            pnlMount.Controls.Add(new Label
            {
                Text = "10MICRON DIRECT ETHERNET SYNC (TCP PORT 3490 — N.I.N.A. SAFE)",
                Font = new Font("Consolas", 9.5F, FontStyle.Bold),
                ForeColor = AccentGreen,
                Location = new Point(14, 10),
                Size = new Size(490, 20)
            });

            _lblMountOnlineBadge = new Label
            {
                Text = "MOUNT: IP NOT SET",
                Font = new Font("Consolas", 9F, FontStyle.Bold),
                ForeColor = TextMuted,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(508, 10),
                Size = new Size(230, 20)
            };
            pnlMount.Controls.Add(_lblMountOnlineBadge);

            _lblMountTarget = new Label
            {
                Text = "Mount IP: Not configured (click Settings...)",
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Location = new Point(14, 34),
                Size = new Size(460, 20)
            };
            pnlMount.Controls.Add(_lblMountTarget);

            _lblMountSyncStatus = new Label
            {
                Text = "Last sync: Not synced yet",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                Location = new Point(14, 58),
                Size = new Size(460, 36)
            };
            pnlMount.Controls.Add(_lblMountSyncStatus);

            _btnPushWeather = CreateStyledButton("Push Weather Now", 484, 34, 122, 54, Color.FromArgb(21, 128, 61), Color.White);
            _btnPushGps     = CreateStyledButton("Sync GPS Site", 614, 34, 124, 54, Color.FromArgb(109, 40, 217), Color.White);
            pnlMount.Controls.AddRange(new Control[] { _btnPushWeather, _btnPushGps });

            // =================================================================
            // 6. FOOTER STATUS BAR
            // =================================================================
            _lblFooterStatus = new Label
            {
                Text = "Ready. Leave COM Port on Auto-Detect or choose a specific COM port, then click Connect.",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                Location = new Point(16, 732),
                Size = new Size(748, 20)
            };
            Controls.Add(_lblFooterStatus);

            // Wire events
            _btnRefreshPorts.Click += OnRefreshPortsClick;
            _btnConnect.Click += OnConnectToggleClick;
            _btnUnitToggle.Click += OnUnitToggleClick;
            _btnWin2h.Click += delegate { SetTrendWindow(2); };
            _btnWin4h.Click += delegate { SetTrendWindow(4); };
            _btnWin6h.Click += delegate { SetTrendWindow(6); };
            _btnSettings.Click += OnSettingsClick;
            _btnSmartOn.Click += OnSmartOnClick;
            _btnSmartOff.Click += OnSmartOffClick;
            _btnSoftReboot.Click += OnSoftRebootClick;
            _btnPowerPulse.Click += OnPowerPulseClick;
            _btnAbort.Click += OnAbortClick;
            _btnPushWeather.Click += OnPushWeatherClick;
            _btnPushGps.Click += OnPushGpsClick;

            _pollTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _pollTimer.Tick += OnPollTimerTick;

            Load += OnFormLoad;
            FormClosing += OnFormClosing;
        }

        public void AllowFinalClose()
        {
            _allowExit = true;
        }

        private Panel CreateCardPanel(int x, int y, int width, int height)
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
            return panel;
        }

        private Panel CreateMetricTile(
            int x, int y, int width, int height,
            string title, Color accent,
            out Label lblValue, out Label lblSub)
        {
            Panel panel = CreateCardPanel(x, y, width, height);

            var topBar = new Panel
            {
                Location = new Point(1, 1),
                Size = new Size(width - 2, 4),
                BackColor = accent
            };
            panel.Controls.Add(topBar);

            var lblTitle = new Label
            {
                Text = title,
                Font = new Font("Consolas", 9F, FontStyle.Bold),
                ForeColor = TextMuted,
                Location = new Point(10, 12),
                Size = new Size(width - 20, 18),
                TextAlign = ContentAlignment.MiddleCenter
            };
            panel.Controls.Add(lblTitle);

            lblValue = new Label
            {
                Text = "--",
                Font = new Font("Segoe UI", 22F, FontStyle.Bold),
                ForeColor = accent,
                Location = new Point(6, 34),
                Size = new Size(width - 12, 42),
                TextAlign = ContentAlignment.MiddleCenter
            };
            panel.Controls.Add(lblValue);

            lblSub = new Label
            {
                Text = "Waiting for sensor...",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                ForeColor = TextMuted,
                Location = new Point(8, 82),
                Size = new Size(width - 16, 22),
                TextAlign = ContentAlignment.MiddleCenter
            };
            panel.Controls.Add(lblSub);

            return panel;
        }

        private static Label AddGpsField(Panel parent, string caption, int x, int y, int width)
        {
            parent.Controls.Add(new Label
            {
                Text = caption,
                Font = new Font("Consolas", 8F, FontStyle.Bold),
                ForeColor = TextMuted,
                Location = new Point(x, y),
                Size = new Size(width, 14)
            });

            var val = new Label
            {
                Text = "--",
                Font = new Font("Consolas", 10.5F, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(x, y + 14),
                Size = new Size(width, 20)
            };
            parent.Controls.Add(val);
            return val;
        }

        private static Button CreateStyledButton(string text, int x, int y, int w, int h, Color bg, Color fg)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(71, 85, 105);
            btn.FlatAppearance.BorderSize = 1;
            return btn;
        }

        private void OnFormLoad(object sender, EventArgs e)
        {
            SharedHardware.LoadProfile();
            PopulateComPorts(SharedHardware.Settings.ComPort);
            RefreshMountConfigBanner();
            UpdateUiConnectionState();

            // If N.I.N.A. already has the hardware connected, immediately attach to live polling!
            if (SharedHardware.IsHardwareConnected)
            {
                _pollTimer.Start();
                TriggerImmediatePoll();
            }
            else if (!_hideOnClose)
            {
                // Standalone launch: start timer (polls once connected) and auto-attempt connect cleanly
                SetFooter("Click Connect (Auto-Detect is enabled by default) to read live BME280, GPS, and Relay telemetry.", TextMuted);
                _pollTimer.Start();
            }
            else
            {
                _pollTimer.Start();
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            bool keepInTray = LocalServer.HasActiveComClients || SharedHardware.IsHardwareConnected;
            if (_hideOnClose && !_allowExit && keepInTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _pollTimer.Stop();
            if (_dashboardConnected)
            {
                try { SharedHardware.Disconnect(_dashboardClientId); } catch { }
                _dashboardConnected = false;
            }
        }

        private void PopulateComPorts(string preferredPort)
        {
            _cmbComPort.Items.Clear();
            _cmbComPort.Items.Add(AutoDetectLabel);

            string[] ports = SerialPort.GetPortNames();
            Array.Sort(ports, StringComparer.OrdinalIgnoreCase);
            foreach (string p in ports)
            {
                _cmbComPort.Items.Add(p);
            }

            if (string.IsNullOrWhiteSpace(preferredPort))
            {
                _cmbComPort.SelectedIndex = 0;
                return;
            }

            int idx = _cmbComPort.FindStringExact(preferredPort.Trim());
            if (idx >= 0)
            {
                _cmbComPort.SelectedIndex = idx;
            }
            else
            {
                _cmbComPort.Items.Add(preferredPort.Trim());
                _cmbComPort.SelectedIndex = _cmbComPort.Items.Count - 1;
            }
        }

        private string GetSelectedComPortSetting()
        {
            string selected = _cmbComPort.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selected) ||
                string.Equals(selected, AutoDetectLabel, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
            return selected.Trim();
        }

        private void RefreshMountConfigBanner()
        {
            DriverSettings cfg = SharedHardware.Settings;
            if (string.IsNullOrWhiteSpace(cfg.MountIpAddress))
            {
                _lblMountTarget.Text = "Mount IP: Not configured (click Settings... to enable Ethernet TCP:3490 sync & Smart ON/OFF)";
                _lblMountTarget.ForeColor = TextMuted;
                _lblMountOnlineBadge.Text = "MOUNT: IP NOT SET";
                _lblMountOnlineBadge.ForeColor = TextMuted;
            }
            else
            {
                string autoText = cfg.MountAutoSyncEnabled
                    ? ("Auto-Sync ON (" + cfg.MountSyncIntervalSec + "s" + (cfg.MountSkipSyncWhileTracking ? ", paused if tracking)" : ")"))
                    : "Auto-Sync OFF (manual push)";
                _lblMountTarget.Text = "Mount: " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + "   |   " + autoText;
                _lblMountTarget.ForeColor = cfg.MountAutoSyncEnabled ? AccentGreen : TextPrimary;
                if (!SharedHardware.HasValidMountProbe)
                {
                    _lblMountOnlineBadge.Text = "MOUNT: CHECKING...";
                    _lblMountOnlineBadge.ForeColor = TextMuted;
                }
                else if (SharedHardware.CachedMountOnline)
                {
                    _lblMountOnlineBadge.Text = "MOUNT: ONLINE (TCP:" + cfg.MountTcpPort + ")";
                    _lblMountOnlineBadge.ForeColor = AccentGreen;
                }
                else
                {
                    _lblMountOnlineBadge.Text = "MOUNT: OFFLINE";
                    _lblMountOnlineBadge.ForeColor = AccentAmber;
                }
            }

            string lastSync = SharedHardware.LastMountSyncSummary;
            DateTime lastUtc = SharedHardware.LastMountSyncUtc;
            if (lastUtc != DateTime.MinValue)
            {
                _lblMountSyncStatus.Text = "Last sync (" + lastUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "): " + lastSync;
            }
            else
            {
                _lblMountSyncStatus.Text = "Last sync: " + lastSync;
            }
        }

        private void UpdateUiConnectionState()
        {
            bool hwConnected = SharedHardware.IsHardwareConnected;
            int clients = SharedHardware.ActiveClientCount;
            string activePort = SharedHardware.ActiveComPortName;

            if (hwConnected)
            {
                string shareNote = clients > 1
                    ? " (" + clients + " clients sharing port)"
                    : (_dashboardConnected ? " (Dashboard)" : " (ASCOM Client)");
                _lblConnBadge.Text = "CONNECTED: " + activePort + " | FW " + SharedHardware.FirmwareVersion + shareNote;
                _lblConnBadge.ForeColor = AccentGreen;
            }
            else if (_dashboardConnected)
            {
                _lblConnBadge.Text = "RECONNECTING USB...";
                _lblConnBadge.ForeColor = AccentAmber;
            }
            else
            {
                _lblConnBadge.Text = "DISCONNECTED";
                _lblConnBadge.ForeColor = TextMuted;
            }

            if (_dashboardConnected)
            {
                _btnConnect.Text = hwConnected ? "Disconnect" : "Cancel";
                _btnConnect.BackColor = Color.FromArgb(71, 85, 105);
            }
            else
            {
                _btnConnect.Text = hwConnected ? "Attach" : "Connect";
                _btnConnect.BackColor = Color.FromArgb(2, 132, 199);
            }

            _cmbComPort.Enabled = !hwConnected && !_dashboardConnected;
            _btnRefreshPorts.Enabled = !hwConnected && !_dashboardConnected;

            bool controlsEnabled = hwConnected;
            bool hasMountIp = !string.IsNullOrWhiteSpace(SharedHardware.Settings.MountIpAddress);
            _btnSmartOn.Enabled = controlsEnabled && hasMountIp;
            _btnSmartOff.Enabled = controlsEnabled && hasMountIp;
            _btnSoftReboot.Enabled = controlsEnabled;
            _btnPowerPulse.Enabled = controlsEnabled;
            _btnAbort.Enabled = controlsEnabled;
            _btnPushGps.Enabled = hwConnected && _hasValidGpsFix;

            if (!hwConnected)
            {
                _hasValidGpsFix = false;
                _lblTempVal.Text = "--";
                _lblTempSub.Text = "Disconnected";
                _lblHumVal.Text = "--";
                _lblHumSub.Text = "Disconnected";
                _lblPresVal.Text = "--";
                _lblPresSub.Text = "Disconnected";
                _lblDewVal.Text = "--";
                _lblDewSub.Text = "Disconnected";

                _lblGpsBadge.Text = "DISCONNECTED";
                _lblGpsBadge.ForeColor = TextMuted;
                _lblGpsLat.Text = "--";
                _lblGpsLon.Text = "--";
                _lblGpsAlt.Text = "--";
                _lblGpsSats.Text = "--";
                _lblGpsHdop.Text = "--";
                _lblGpsUtc.Text = "--";

                _lblRelayState.Text = "RELAY: --";
                _lblRelayState.ForeColor = TextMuted;
                _lblFsmState.Text = "Controller State: Disconnected";
                _lblRemaining.Text = "";
                _prgSequence.Value = 0;
            }
        }

        private void OnRefreshPortsClick(object sender, EventArgs e)
        {
            string current = GetSelectedComPortSetting();
            PopulateComPorts(current);
            SetFooter("COM port list refreshed (" + SerialPort.GetPortNames().Length + " port(s) detected).", AccentCyan);
        }

        private void OnConnectToggleClick(object sender, EventArgs e)
        {
            if (_dashboardConnected)
            {
                try
                {
                    SharedHardware.Disconnect(_dashboardClientId);
                    _dashboardConnected = false;
                    UpdateUiConnectionState();
                    if (SharedHardware.IsHardwareConnected)
                    {
                        SetFooter("Dashboard detached; serial port remains open for active ASCOM client (e.g., N.I.N.A.).", AccentAmber);
                    }
                    else
                    {
                        SetFooter("Disconnected cleanly.", TextMuted);
                    }
                }
                catch (Exception ex)
                {
                    SetFooter("Disconnect error: " + ex.Message, AccentRed);
                }
                return;
            }

            // Persist COM port selection (empty string = Auto-Detect)
            string chosenPort = GetSelectedComPortSetting();
            DriverSettings cfg = SharedHardware.Settings;
            if (!string.Equals(cfg.ComPort, chosenPort, StringComparison.OrdinalIgnoreCase))
            {
                cfg.ComPort = chosenPort;
                try { SharedHardware.SaveProfile(cfg); } catch { }
            }

            _btnConnect.Enabled = false;
            SetFooter(string.IsNullOrEmpty(chosenPort)
                ? "Auto-detecting 10M-USB-RST across COM ports..."
                : "Connecting to " + chosenPort + "...", AccentCyan);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    SharedHardware.Connect(_dashboardClientId);
                    SafeInvoke(delegate
                    {
                        _dashboardConnected = true;
                        _btnConnect.Enabled = true;
                        UpdateUiConnectionState();
                        SetFooter("Connected on " + SharedHardware.ActiveComPortName + " (FW " + SharedHardware.FirmwareVersion + "). Live telemetry active.", AccentGreen);
                        TriggerImmediatePoll();
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate
                    {
                        _btnConnect.Enabled = true;
                        UpdateUiConnectionState();
                        SetFooter("Connect failed: " + ex.Message, AccentRed);
                    });
                }
            });
        }

        private void OnSettingsClick(object sender, EventArgs e)
        {
            using (var dlg = new SetupDialogForm())
            {
                dlg.ShowDialog(this);
            }
            SharedHardware.LoadProfile();
            PopulateComPorts(SharedHardware.Settings.ComPort);
            RefreshMountConfigBanner();
            UpdateUiConnectionState();
        }

        private void TriggerMountOnlineProbeAsync()
        {
            if (string.IsNullOrWhiteSpace(SharedHardware.Settings.MountIpAddress)) return;
            if (Interlocked.Exchange(ref _mountProbeInProgress, 1) != 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    SharedHardware.IsMountOnline(forceRefresh: false);
                }
                finally
                {
                    Interlocked.Exchange(ref _mountProbeInProgress, 0);
                }
                SafeInvoke(delegate { RefreshMountConfigBanner(); });
            });
        }

        private void OnPollTimerTick(object sender, EventArgs e)
        {
            if (!Visible) return;

            RefreshMountConfigBanner();
            UpdateUiConnectionState();
            TriggerMountOnlineProbeAsync();

            if (!SharedHardware.IsHardwareConnected)
            {
                // If user or ASCOM client was connected and USB glitched, attempt background recovery
                if (_dashboardConnected && Interlocked.Exchange(ref _pollInProgress, 1) == 0)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        bool reconnected = false;
                        try { reconnected = SharedHardware.TryReconnectIfNeeded(); }
                        finally { Interlocked.Exchange(ref _pollInProgress, 0); }
                        if (reconnected)
                        {
                            SafeInvoke(delegate
                            {
                                UpdateUiConnectionState();
                                SetFooter("USB reconnected automatically on " + SharedHardware.ActiveComPortName + ".", AccentGreen);
                                TriggerImmediatePoll();
                            });
                        }
                    });
                }
                return;
            }
            TriggerImmediatePoll();
        }

        private void TriggerImmediatePoll()
        {
            if (!SharedHardware.IsHardwareConnected) return;
            if (Interlocked.Exchange(ref _pollInProgress, 1) != 0) return;

            int cycle = Interlocked.Increment(ref _pollCycleCount);
            bool fetchSlowSensors = (cycle == 1 || (cycle % 2) == 0);

            ThreadPool.QueueUserWorkItem(delegate
            {
                DeviceStatus status = null;
                EnvironmentReading env = null;
                GpsReading gps = null;
                string envErr = null;
                string gpsErr = null;
                string fatalErr = null;

                try
                {
                    status = SharedHardware.GetStatus(forceRefresh: true);
                    if (fetchSlowSensors)
                    {
                        try { env = SharedHardware.GetEnvironment(forceRefresh: true); }
                        catch (Exception ex) { envErr = ex.Message; }

                        try { gps = SharedHardware.GetGps(); }
                        catch (Exception ex) { gpsErr = ex.Message; }
                    }
                }
                catch (Exception ex)
                {
                    fatalErr = ex.Message;
                }
                finally
                {
                    Interlocked.Exchange(ref _pollInProgress, 0);
                }

                SafeInvoke(delegate
                {
                    if (!string.IsNullOrEmpty(fatalErr))
                    {
                        SetFooter("Telemetry warning: " + fatalErr, AccentRed);
                        UpdateUiConnectionState();
                        return;
                    }

                    if (status != null) ApplyStatus(status);
                    if (env != null) ApplyEnvironment(env);
                    else if (!string.IsNullOrEmpty(envErr)) ApplyEnvironmentError(envErr);

                    if (gps != null) ApplyGps(gps);
                    else if (!string.IsNullOrEmpty(gpsErr)) ApplyGpsError(gpsErr);

                    SetFooter("Live readout updated at " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) +
                              "  |  Port: " + SharedHardware.ActiveComPortName, TextMuted);
                });
            });
        }

        private void ApplyStatus(DeviceStatus st)
        {
            if (st.SafetyFault)
            {
                _lblRelayState.Text = "SAFETY FAULT — RELAY OPEN";
                _lblRelayState.ForeColor = AccentRed;
            }
            else if (st.RelayClosed)
            {
                _lblRelayState.Text = "RELAY: CLOSED (ACTIVE)";
                _lblRelayState.ForeColor = AccentAmber;
            }
            else
            {
                _lblRelayState.Text = "RELAY: OPEN (SAFE)";
                _lblRelayState.ForeColor = AccentGreen;
            }

            _lblFsmState.Text = "Controller State: " + st.State + (st.SafetyFault ? "  [Send ABORT to clear fault]" : "");

            if (st.IsIdle || st.RemainingMs <= 0)
            {
                _activeSeqTotalMs = 0;
                _lblRemaining.Text = "Standby";
                _lblRemaining.ForeColor = TextMuted;
                _prgSequence.Value = 0;
            }
            else
            {
                if (st.RemainingMs > _activeSeqTotalMs)
                {
                    _activeSeqTotalMs = st.RemainingMs;
                }
                double remSec = st.RemainingMs / 1000.0;
                _lblRemaining.Text = "Remaining: " + remSec.ToString("0.0", CultureInfo.InvariantCulture) + " s";
                _lblRemaining.ForeColor = AccentAmber;

                int pct = _activeSeqTotalMs > 0
                    ? Math.Max(0, Math.Min(100, (int)Math.Round(100.0 * (_activeSeqTotalMs - st.RemainingMs) / _activeSeqTotalMs)))
                    : 0;
                _prgSequence.Value = pct;
            }
        }

        private void OnUnitToggleClick(object sender, EventArgs e)
        {
            _useFahrenheit = !_useFahrenheit;
            _btnUnitToggle.Text = _useFahrenheit ? "Units: °F" : "Units: °C";
            if (_lastEnv != null)
            {
                RenderEnvironmentTiles(_lastEnv);
            }
            _trendCanvas.Invalidate();
        }

        private void SetTrendWindow(int hours)
        {
            _trendWindowHours = hours;
            Color activeBg = Color.FromArgb(2, 132, 199);
            Color idleBg = Color.FromArgb(51, 65, 85);
            _btnWin2h.BackColor = hours == 2 ? activeBg : idleBg;
            _btnWin4h.BackColor = hours == 4 ? activeBg : idleBg;
            _btnWin6h.BackColor = hours == 6 ? activeBg : idleBg;
            _trendCanvas.Invalidate();
        }

        private void RecordTrendSample(EnvironmentReading env)
        {
            DateTime now = DateTime.UtcNow;
            if (_trendHistory.Count > 0 && (now - _lastTrendRecordUtc).TotalSeconds < MinTrendSampleIntervalSec)
            {
                return;
            }
            _lastTrendRecordUtc = now;
            _trendHistory.Add(new TrendSample
            {
                TimestampUtc = now,
                TempC = env.TemperatureC,
                DewSpreadC = env.TemperatureC - env.DewPointC,
                PressureHpa = env.PressureHpa
            });

            DateTime cutoff = now.AddHours(-MaxTrendHistoryHours);
            while (_trendHistory.Count > 0 && _trendHistory[0].TimestampUtc < cutoff)
            {
                _trendHistory.RemoveAt(0);
            }
            _trendCanvas.Invalidate();
        }

        private void OnTrendCanvasPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BgCardInner);

            int totalW = _trendCanvas.Width;
            int totalH = _trendCanvas.Height;
            int gap = 8;
            int chartW = (totalW - gap * 2) / 3;

            DateTime cutoff = DateTime.UtcNow.AddHours(-_trendWindowHours);
            var visible = new List<TrendSample>();
            for (int i = 0; i < _trendHistory.Count; i++)
            {
                if (_trendHistory[i].TimestampUtc >= cutoff)
                    visible.Add(_trendHistory[i]);
            }

            string tUnit = _useFahrenheit ? "°F" : "°C";
            DrawMiniChart(g, 0, 0, chartW, totalH, "TEMP (" + tUnit + ")", AccentCyan, visible,
                delegate(TrendSample s) { return _useFahrenheit ? (s.TempC * 9.0 / 5.0 + 32.0) : s.TempC; },
                "0.0", double.NaN);

            double dewWarn = _useFahrenheit ? 3.6 : 2.0; // 2.0 deg C dew risk line
            DrawMiniChart(g, chartW + gap, 0, chartW, totalH, "DEW SPREAD (" + tUnit + ")", AccentGreen, visible,
                delegate(TrendSample s) { return _useFahrenheit ? (s.DewSpreadC * 9.0 / 5.0) : s.DewSpreadC; },
                "0.0", dewWarn);

            DrawMiniChart(g, (chartW + gap) * 2, 0, totalW - (chartW + gap) * 2, totalH, "PRESSURE (hPa)", AccentAmber, visible,
                delegate(TrendSample s) { return s.PressureHpa; },
                "0.0", double.NaN);
        }

        private void DrawMiniChart(
            Graphics g, int x, int y, int w, int h,
            string title, Color lineColor,
            List<TrendSample> samples,
            Func<TrendSample, double> selector,
            string fmt,
            double warningRefVal)
        {
            using (var borderPen = new Pen(BorderSubtle, 1))
                g.DrawRectangle(borderPen, x, y, w - 1, h - 1);

            using (var fCap = new Font("Consolas", 7.5F, FontStyle.Bold))
            using (var fVal = new Font("Consolas", 7.5F, FontStyle.Regular))
            using (var brMuted = new SolidBrush(TextMuted))
            using (var brCol = new SolidBrush(lineColor))
            {
                g.DrawString(title, fCap, brMuted, x + 6, y + 4);

                if (samples.Count < 2)
                {
                    string hint = samples.Count == 1
                        ? "Latest: " + selector(samples[0]).ToString(fmt, CultureInfo.InvariantCulture) + " (collecting...)"
                        : "Collecting live trend...";
                    g.DrawString(hint, fVal, brMuted, x + 6, y + h / 2 - 4);
                    return;
                }

                double minV = double.MaxValue, maxV = double.MinValue;
                for (int i = 0; i < samples.Count; i++)
                {
                    double v = selector(samples[i]);
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                }
                if (!double.IsNaN(warningRefVal))
                {
                    if (warningRefVal < minV) minV = warningRefVal;
                    if (warningRefVal > maxV) maxV = warningRefVal;
                }

                double firstV = selector(samples[0]);
                double lastV = selector(samples[samples.Count - 1]);
                double delta = lastV - firstV;
                string arrow = Math.Abs(delta) < 0.05 ? "▬" : (delta > 0 ? "▲" : "▼");
                string deltaStr = arrow + (delta >= 0 ? "+" : "") + delta.ToString(fmt, CultureInfo.InvariantCulture);

                using (var sfR = new StringFormat { Alignment = StringAlignment.Far })
                {
                    g.DrawString(deltaStr, fCap, brCol, x + w - 5, y + 4, sfR);
                }

                double span = Math.Max(0.4, maxV - minV);
                double pad = span * 0.15;
                double lo = minV - pad;
                double hi = maxV + pad;

                int plotX = x + 6;
                int plotY = y + 20;
                int plotW = w - 12;
                int plotH = h - 26;

                // Optional dew warning threshold line
                if (!double.IsNaN(warningRefVal) && warningRefVal >= lo && warningRefVal <= hi)
                {
                    float wy = plotY + plotH - (float)((warningRefVal - lo) / (hi - lo) * plotH);
                    using (var warnPen = new Pen(Color.FromArgb(140, AccentRed), 1f))
                    {
                        warnPen.DashStyle = DashStyle.Dash;
                        g.DrawLine(warnPen, plotX, wy, plotX + plotW, wy);
                    }
                }

                var pts = new PointF[samples.Count];
                for (int i = 0; i < samples.Count; i++)
                {
                    float px = plotX + (float)i / (samples.Count - 1) * plotW;
                    double v = selector(samples[i]);
                    float py = plotY + plotH - (float)((v - lo) / (hi - lo) * plotH);
                    pts[i] = new PointF(px, py);
                }

                // Subtle translucent fill under curve
                var fillPts = new PointF[pts.Length + 2];
                Array.Copy(pts, fillPts, pts.Length);
                fillPts[pts.Length]     = new PointF(pts[pts.Length - 1].X, plotY + plotH);
                fillPts[pts.Length + 1] = new PointF(pts[0].X, plotY + plotH);
                using (var fillBr = new SolidBrush(Color.FromArgb(36, lineColor)))
                    g.FillPolygon(fillBr, fillPts);

                using (var linePen = new Pen(lineColor, 1.8f))
                    g.DrawLines(linePen, pts);

                // Latest value dot
                PointF lastPt = pts[pts.Length - 1];
                g.FillEllipse(brCol, lastPt.X - 2.5f, lastPt.Y - 2.5f, 5f, 5f);
            }
        }

        private void ApplyEnvironment(EnvironmentReading env)
        {
            _lastEnv = env;
            RenderEnvironmentTiles(env);
            RecordTrendSample(env);
        }

        private void RenderEnvironmentTiles(EnvironmentReading env)
        {
            double tempF = (env.TemperatureC * 9.0 / 5.0) + 32.0;
            double dewF = (env.DewPointC * 9.0 / 5.0) + 32.0;
            double spreadC = env.TemperatureC - env.DewPointC;
            double spreadF = spreadC * 9.0 / 5.0;

            if (_useFahrenheit)
            {
                _lblTempVal.Text = tempF.ToString("0.0", CultureInfo.InvariantCulture) + " °F";
                _lblTempSub.Text = env.TemperatureC.ToString("0.0", CultureInfo.InvariantCulture) + " °C";
                _lblDewVal.Text = dewF.ToString("0.0", CultureInfo.InvariantCulture) + " °F";
                _lblDewSub.Text = "Spread: +" + spreadF.ToString("0.0", CultureInfo.InvariantCulture) + " °F";
            }
            else
            {
                _lblTempVal.Text = env.TemperatureC.ToString("0.0", CultureInfo.InvariantCulture) + " °C";
                _lblTempSub.Text = tempF.ToString("0.0", CultureInfo.InvariantCulture) + " °F";
                _lblDewVal.Text = env.DewPointC.ToString("0.0", CultureInfo.InvariantCulture) + " °C";
                _lblDewSub.Text = "Spread: +" + spreadC.ToString("0.0", CultureInfo.InvariantCulture) + " °C";
            }

            _lblHumVal.Text = env.HumidityPct.ToString("0.0", CultureInfo.InvariantCulture) + " %";
            _lblHumSub.Text = "Sensor: " + env.SensorModel;

            _lblPresVal.Text = env.PressureHpa.ToString("0.0", CultureInfo.InvariantCulture);
            _lblPresSub.Text = "hPa (mbar)";
            if (spreadC < 1.5)
            {
                _lblDewSub.ForeColor = AccentRed;
            }
            else if (spreadC < 3.5)
            {
                _lblDewSub.ForeColor = AccentAmber;
            }
            else
            {
                _lblDewSub.ForeColor = AccentGreen;
            }
        }

        private void ApplyEnvironmentError(string err)
        {
            _lblTempVal.Text = "ERR";
            _lblTempSub.Text = "Check BME280 I2C";
            _lblHumVal.Text = "--";
            _lblHumSub.Text = err.Length > 24 ? err.Substring(0, 24) : err;
            _lblPresVal.Text = "--";
            _lblDewVal.Text = "--";
        }

        private void ApplyGps(GpsReading gps)
        {
            _hasValidGpsFix = gps.HasFix;
            _btnPushGps.Enabled = SharedHardware.IsHardwareConnected && gps.HasFix;

            if (gps.HasFix)
            {
                _lblGpsBadge.Text = "3D FIX LOCKED (" + gps.Satellites + " SATS)";
                _lblGpsBadge.ForeColor = AccentGreen;

                string latDir = gps.LatitudeDeg >= 0 ? "N" : "S";
                string lonDir = gps.LongitudeDeg >= 0 ? "E" : "W";
                _lblGpsLat.Text = Math.Abs(gps.LatitudeDeg).ToString("0.00000", CultureInfo.InvariantCulture) + "° " + latDir;
                _lblGpsLon.Text = Math.Abs(gps.LongitudeDeg).ToString("0.00000", CultureInfo.InvariantCulture) + "° " + lonDir;
                _lblGpsAlt.Text = gps.AltitudeM.ToString("0.0", CultureInfo.InvariantCulture) + " m";
                _lblGpsSats.Text = gps.Satellites.ToString(CultureInfo.InvariantCulture);
                _lblGpsHdop.Text = gps.Hdop.ToString("0.00", CultureInfo.InvariantCulture);
                _lblGpsUtc.Text = string.IsNullOrEmpty(gps.UtcIso) ? "--" : gps.UtcIso;
            }
            else
            {
                _lblGpsBadge.Text = "SEARCHING SATELLITES (" + gps.Satellites + " SATS)";
                _lblGpsBadge.ForeColor = AccentAmber;
                _lblGpsLat.Text = "Acquiring fix...";
                _lblGpsLon.Text = "Acquiring fix...";
                _lblGpsAlt.Text = "--";
                _lblGpsSats.Text = gps.Satellites.ToString(CultureInfo.InvariantCulture);
                _lblGpsHdop.Text = gps.Hdop < 90.0 ? gps.Hdop.ToString("0.00", CultureInfo.InvariantCulture) : "--";
                _lblGpsUtc.Text = string.IsNullOrEmpty(gps.UtcIso) ? "Waiting for GPS UTC..." : gps.UtcIso;
            }
        }

        private void ApplyGpsError(string err)
        {
            _hasValidGpsFix = false;
            _btnPushGps.Enabled = false;
            _lblGpsBadge.Text = "GPS ERROR";
            _lblGpsBadge.ForeColor = AccentRed;
            _lblGpsUtc.Text = err;
        }

        private void OnSmartOnClick(object sender, EventArgs e)
        {
            DriverSettings cfg = SharedHardware.Settings;
            if (string.IsNullOrWhiteSpace(cfg.MountIpAddress))
            {
                SetFooter("Configure your 10Micron Mount IP in Settings... to use Smart Power ON.", AccentAmber);
                return;
            }

            RunAsyncControlAction("Checking mount status on " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + " (Smart Power ON)...", delegate
            {
                return SharedHardware.TriggerSmartPower(turnOn: true);
            });
        }

        private void OnSmartOffClick(object sender, EventArgs e)
        {
            DriverSettings cfg = SharedHardware.Settings;
            if (string.IsNullOrWhiteSpace(cfg.MountIpAddress))
            {
                SetFooter("Configure your 10Micron Mount IP in Settings... to use Smart Power OFF.", AccentAmber);
                return;
            }

            DialogResult ans = MessageBox.Show(
                this,
                "Check mount status on " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + " and send a Graceful Power OFF pulse ONLY if the mount is currently ONLINE?\n\n" +
                "Make sure the telescope is parked before shutting down.",
                "Confirm Smart Graceful Power OFF",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (ans != DialogResult.Yes) return;

            RunAsyncControlAction("Checking mount status on " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + " (Smart Power OFF)...", delegate
            {
                return SharedHardware.TriggerSmartPower(turnOn: false);
            });
        }

        private void OnSoftRebootClick(object sender, EventArgs e)
        {
            DriverSettings cfg = SharedHardware.Settings;
            DialogResult ans = MessageBox.Show(
                this,
                "Trigger a GRACEFUL SOFT REBOOT on the 10Micron GM1000HPS V2?\n\n" +
                "Sequence:\n" +
                "  1. Power Pulse (" + cfg.PulseMs + " ms) -> Graceful Linux shutdown\n" +
                "  2. Cooldown Wait (" + (cfg.SoftWaitMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " s)\n" +
                "  3. Power Pulse (" + cfg.PulseMs + " ms) -> Power mount back ON\n\n" +
                "Make sure the telescope is parked or safe before continuing.",
                "Confirm 10Micron Soft Reboot",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);

            if (ans != DialogResult.Yes) return;

            RunAsyncControlAction("Starting Soft Reboot sequence...", delegate
            {
                SharedHardware.TriggerSoftReboot();
                return "Soft Reboot sequence started on 10Micron EXT. SWITCH.";
            });
        }

        private void OnPowerPulseClick(object sender, EventArgs e)
        {
            DriverSettings cfg = SharedHardware.Settings;
            DialogResult ans = MessageBox.Show(
                this,
                "Send a single " + cfg.PulseMs + " ms Power Toggle Pulse to the 10Micron EXT. SWITCH port?\n\n" +
                "• If the mount is OFF -> turns it ON.\n" +
                "• If the mount is ON -> initiates graceful Linux shutdown.",
                "Confirm Power Pulse",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);

            if (ans != DialogResult.Yes) return;

            RunAsyncControlAction("Sending " + cfg.PulseMs + " ms Power Pulse...", delegate
            {
                SharedHardware.TriggerPulse();
                return "Power Pulse triggered (" + cfg.PulseMs + " ms).";
            });
        }

        private void OnAbortClick(object sender, EventArgs e)
        {
            // Emergency stop: never prompt for confirmation!
            RunAsyncControlAction("Sending emergency ABORT...", delegate
            {
                SharedHardware.TriggerAbort();
                return "ABORT sent — Relay forced OPEN immediately.";
            });
        }

        private void OnPushWeatherClick(object sender, EventArgs e)
        {
            DriverSettings cfg = SharedHardware.Settings;
            if (string.IsNullOrWhiteSpace(cfg.MountIpAddress))
            {
                SetFooter("Enter your 10Micron Mount IP in Settings... first.", AccentAmber);
                return;
            }

            RunAsyncControlAction("Pushing BME280 Temperature & Pressure to " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + "...", delegate
            {
                return SharedHardware.SyncWeatherToMountNow(GetSelectedComPortSetting());
            });
        }

        private void OnPushGpsClick(object sender, EventArgs e)
        {
            DriverSettings cfg = SharedHardware.Settings;
            if (string.IsNullOrWhiteSpace(cfg.MountIpAddress))
            {
                SetFooter("Enter your 10Micron Mount IP in Settings... first.", AccentAmber);
                return;
            }
            if (!_hasValidGpsFix)
            {
                SetFooter("Waiting for a valid 3D GPS fix before syncing site coordinates.", AccentAmber);
                return;
            }

            DialogResult confirm = MessageBox.Show(
                this,
                "Push GPS Site Latitude, Longitude, and Elevation to the 10Micron mount at " +
                cfg.MountIpAddress + ":" + cfg.MountTcpPort + "?\n\n" +
                "Note: Updating site coordinates modifies the mount's active observatory location.",
                "Confirm 10Micron GPS Site Sync",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            RunAsyncControlAction("Syncing GPS Lat/Lon/Elevation to " + cfg.MountIpAddress + ":" + cfg.MountTcpPort + "...", delegate
            {
                return SharedHardware.SyncGpsToMountNow(GetSelectedComPortSetting());
            });
        }

        private void RunAsyncControlAction(string progressMsg, Func<string> action)
        {
            if (Interlocked.Exchange(ref _actionInProgress, 1) != 0)
            {
                SetFooter("Another action is currently running — please wait...", AccentAmber);
                return;
            }

            SetFooter(progressMsg, AccentCyan);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string result = action();
                    SafeInvoke(delegate
                    {
                        RefreshMountConfigBanner();
                        SetFooter(result, AccentGreen);
                        TriggerImmediatePoll();
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate
                    {
                        RefreshMountConfigBanner();
                        SetFooter("Error: " + ex.Message, AccentRed);
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _actionInProgress, 0);
                }
            });
        }

        private void SetFooter(string message, Color color)
        {
            _lblFooterStatus.Text = message;
            _lblFooterStatus.ForeColor = color;
        }

        private void SafeInvoke(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke(action);
                }
                else
                {
                    action();
                }
            }
            catch
            {
                // Ignore race during form shutdown
            }
        }
    }
}
