using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
#if !STANDALONE_NO_ASCOM
using System.Security.Principal;
#endif
using System.Threading;
using System.Windows.Forms;
#if !STANDALONE_NO_ASCOM
using ASCOM.Utilities;
using Microsoft.Win32;
#endif

namespace ASCOM.TenMicronReset
{
#if !STANDALONE_NO_ASCOM
    /// <summary>
    /// Standard COM IClassFactory interface for out-of-process Local Server activation.
    /// Must be ComVisible(true) with IntPtr/PreserveSig so Windows COM SCM can QueryInterface
    /// and receive the exact interface pointer requested in riid (IDispatch, ISwitchV3, etc.).
    /// </summary>
    [ComImport]
    [ComVisible(true)]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("00000001-0000-0000-C000-000000000046")]
    public interface IClassFactory
    {
        [PreserveSig]
        int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject);

        [PreserveSig]
        int LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
    }

    [ComVisible(true)]
    public sealed class SwitchClassFactory : IClassFactory
    {
        private static readonly Guid IID_IUnknown = new Guid("00000000-0000-0000-C000-000000000046");

        private readonly Type _driverType;
        private readonly Guid _classId;
        private readonly string _progId;
        private readonly string _description;
        private uint _cookie;

        public Guid ClassId { get { return _classId; } }
        public string ProgId { get { return _progId; } }
        public string Description { get { return _description; } }

        public SwitchClassFactory(Type driverType, string progId, string description)
        {
            _driverType = driverType;
            _classId = Marshal.GenerateGuidForType(driverType);
            _progId = progId;
            _description = description;
        }

        public bool RegisterClassObject()
        {
            const uint CLSCTX_LOCAL_SERVER = 4;
            const uint REGCLS_MULTIPLEUSE = 1;
            const uint REGCLS_SUSPENDED = 4;

            Guid clsid = ClassId;
            int hr = CoRegisterClassObject(
                ref clsid,
                this,
                CLSCTX_LOCAL_SERVER,
                REGCLS_MULTIPLEUSE | REGCLS_SUSPENDED,
                out _cookie);

            return hr == 0;
        }

        public static bool ResumeClassObjects()
        {
            return CoResumeClassObjects() == 0;
        }

        public void RevokeClassObject()
        {
            if (_cookie != 0)
            {
                CoRevokeClassObject(_cookie);
                _cookie = 0;
            }
        }

        public int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject)
        {
            const int S_OK = 0;
            const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);
            const int E_FAIL = unchecked((int)0x80004005);

            ppvObject = IntPtr.Zero;
            if (pUnkOuter != IntPtr.Zero)
            {
                return CLASS_E_NOAGGREGATION;
            }

            try
            {
                object instance = Activator.CreateInstance(_driverType);
                IntPtr pUnk = Marshal.GetIUnknownForObject(instance);
                try
                {
                    if (riid == IID_IUnknown)
                    {
                        ppvObject = pUnk;
                        pUnk = IntPtr.Zero;
                        return S_OK;
                    }

                    return Marshal.QueryInterface(pUnk, ref riid, out ppvObject);
                }
                finally
                {
                    if (pUnk != IntPtr.Zero)
                    {
                        Marshal.Release(pUnk);
                    }
                }
            }
            catch
            {
                ppvObject = IntPtr.Zero;
                return E_FAIL;
            }
        }

        public int LockServer(bool fLock)
        {
            if (fLock)
            {
                LocalServer.CountLock();
            }
            else
            {
                LocalServer.UncountLock();
                LocalServer.ExitIf();
            }
            return 0;
        }

        [DllImport("ole32.dll")]
        private static extern int CoRegisterClassObject(
            [In] ref Guid rclsid,
            [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
            uint dwClsContext,
            uint flags,
            out uint lpdwRegister);

        [DllImport("ole32.dll")]
        private static extern int CoResumeClassObjects();

        [DllImport("ole32.dll")]
        private static extern int CoRevokeClassObject(uint dwRegister);
    }
#endif

    /// <summary>
    /// ASCOM Platform 7/6 compliant COM Local Server lifecycle & registration host.
    /// Also runs cleanly in Standalone Windows Mode (zero ASCOM Platform required).
    /// </summary>
    internal static class LocalServer
    {
        public const string AppIdGuid = "{A9E7D412-5C8B-4F31-9B10-10A1C0D00004}";
        private const string ShowGuiEventName = @"Local\ASCOM_TenMicronReset_ShowDashboard";

        private static int _objectsCount;
        private static int _serverLocks;
        private static uint _mainThreadId;
        private static bool _startedByCom;
        private static bool _dashboardVisible;
#if !STANDALONE_NO_ASCOM
        private static readonly List<SwitchClassFactory> _factories = new List<SwitchClassFactory>();
#endif

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool PostThreadMessage(uint idThread, uint msg, UIntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private const uint WM_QUIT = 0x0012;

        public static void CountObject() { Interlocked.Increment(ref _objectsCount); }
        public static void UncountObject() { Interlocked.Decrement(ref _objectsCount); }
        public static void CountLock() { Interlocked.Increment(ref _serverLocks); }
        public static void UncountLock() { Interlocked.Decrement(ref _serverLocks); }

        public static bool HasActiveComClients
        {
            get { return Volatile.Read(ref _objectsCount) > 0 || Volatile.Read(ref _serverLocks) > 0; }
        }

        public static void ExitIf()
        {
            if (!_startedByCom && (_dashboardVisible || SharedHardware.IsHardwareConnected)) return;
            if (!HasActiveComClients && !_dashboardVisible && !SharedHardware.IsHardwareConnected)
            {
                PostThreadMessage(_mainThreadId, WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
            }
        }

        public static int Run(string[] args)
        {
            bool openSetupOnly = false;
            bool doReg = false;
            bool doUnreg = false;
            bool quiet = false;
            foreach (string rawArg in args)
            {
                string cmd = rawArg.Trim().ToLowerInvariant();
                if (cmd == "/regserver" || cmd == "-regserver" || cmd == "/register" || cmd == "-register")
                {
                    doReg = true;
                }
                else if (cmd == "/unregserver" || cmd == "-unregserver" || cmd == "/unregister" || cmd == "-unregister")
                {
                    doUnreg = true;
                }
                else if (cmd == "/quiet" || cmd == "-quiet" || cmd == "/s" || cmd == "-s")
                {
                    quiet = true;
                }
                else if (cmd == "/setup" || cmd == "-setup")
                {
                    openSetupOnly = true;
                }
                else if (cmd == "/embedding" || cmd == "-embedding")
                {
                    _startedByCom = true;
                }
            }

            if (doReg) return RegisterServer(quiet);
            if (doUnreg) return UnregisterServer(quiet);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (openSetupOnly)
            {
                using (var dlg = new SetupDialogForm())
                {
                    dlg.ShowDialog();
                }
                return 0;
            }

            // If launched interactively while a Local Server / Dashboard instance is already running
            // (for example started by N.I.N.A.), signal THAT instance to open its Dashboard so there
            // is NEVER a COM port conflict!
            if (!_startedByCom)
            {
                try
                {
                    EventWaitHandle existingSignal;
                    if (EventWaitHandle.TryOpenExisting(ShowGuiEventName, out existingSignal))
                    {
                        try { existingSignal.Set(); }
                        finally { existingSignal.Dispose(); }
                        return 0;
                    }
                }
                catch
                {
                    // Ignore cross-elevation ACL collision
                }
            }

            _mainThreadId = GetCurrentThreadId();
#if !STANDALONE_NO_ASCOM
            var servedDrivers = new[]
            {
                new SwitchClassFactory(typeof(Switch), Switch.DriverProgId, Switch.DriverDescription),
                new SwitchClassFactory(typeof(ObservingConditions), ObservingConditions.DriverProgId, ObservingConditions.DriverDescription)
            };
#endif

            EventWaitHandle showEvent = null;
            try
            {
                showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowGuiEventName);
            }
            catch
            {
                // Ignore cross-elevation ACL collision so COM activation never fails
                showEvent = null;
            }

            using (showEvent)
            using (var shutdownEvent = new ManualResetEvent(false))
            using (var dashboard = new MonitorDashboardForm(hideOnClose: true))
            using (var trayIcon = CreateTrayIcon(dashboard))
            {
                // Force HWND creation so background thread signals can safely BeginInvoke onto UI thread
                if (dashboard.Handle == IntPtr.Zero) { return 1; }

                dashboard.VisibleChanged += delegate
                {
                    _dashboardVisible = dashboard.Visible;
                };
                dashboard.FormClosed += delegate
                {
                    _dashboardVisible = false;
                    Application.ExitThread();
                };

                // Listen for interactive double-clicks while running in background
                if (showEvent != null)
                {
                    var watcher = new Thread(delegate()
                    {
                        WaitHandle[] handles = new WaitHandle[] { showEvent, shutdownEvent };
                        while (true)
                        {
                            int idx = WaitHandle.WaitAny(handles);
                            if (idx == 1) break; // shutdown
                            try
                            {
                                if (!dashboard.IsDisposed && dashboard.IsHandleCreated)
                                {
                                    dashboard.BeginInvoke((Action)delegate { ShowDashboard(dashboard); });
                                }
                            }
                            catch
                            {
                                // Ignore race on exit
                            }
                        }
                    });
                    watcher.IsBackground = true;
                    watcher.Start();
                }

#if !STANDALONE_NO_ASCOM
                // Register BOTH Switch and ObservingConditions COM Class Factories right before entering
                // Application.Run() so COM RPC messages are pumped immediately with zero startup gap!
                foreach (var factory in servedDrivers)
                {
                    if (factory.RegisterClassObject())
                    {
                        _factories.Add(factory);
                    }
                    else if (_startedByCom)
                    {
                        SharedHardware.Log("LocalServer", "CoRegisterClassObject FAILED for " + factory.ProgId);
                        foreach (var reg in _factories) reg.RevokeClassObject();
                        _factories.Clear();
                        return 1;
                    }
                }

                if (_factories.Count > 0 && !SwitchClassFactory.ResumeClassObjects() && _startedByCom)
                {
                    SharedHardware.Log("LocalServer", "CoResumeClassObjects FAILED");
                    foreach (var reg in _factories) reg.RevokeClassObject();
                    _factories.Clear();
                    return 1;
                }

                SharedHardware.Log("LocalServer", "Started (startedByCom=" + _startedByCom + ", factories=" + _factories.Count + ")");
#else
                SharedHardware.Log("LocalServer", "Started in Standalone Windows Mode (no ASCOM Platform required)");
#endif

                try
                {
                    if (!_startedByCom)
                    {
                        ShowDashboard(dashboard);
                    }
                    Application.Run();
                }
                finally
                {
                    shutdownEvent.Set();
                    try
                    {
                        trayIcon.Visible = false;
                        dashboard.AllowFinalClose();
                        if (!dashboard.IsDisposed) dashboard.Close();
                    }
                    catch { }

#if !STANDALONE_NO_ASCOM
                    foreach (var f in _factories)
                    {
                        f.RevokeClassObject();
                    }
                    _factories.Clear();
#endif
                    SharedHardware.Shutdown();
                }
            }

            return 0;
        }

        private static void ShowDashboard(MonitorDashboardForm dashboard)
        {
            if (dashboard == null || dashboard.IsDisposed) return;
            if (!dashboard.Visible)
            {
                dashboard.Show();
            }
            if (dashboard.WindowState == FormWindowState.Minimized)
            {
                dashboard.WindowState = FormWindowState.Normal;
            }
            dashboard.Activate();
            dashboard.BringToFront();
        }

        private static NotifyIcon CreateTrayIcon(MonitorDashboardForm dashboard)
        {
            var menu = new ContextMenuStrip();
            var itemOpen = new ToolStripMenuItem("Open Live Monitor Dashboard");
            itemOpen.Font = new Font(itemOpen.Font, FontStyle.Bold);
            itemOpen.Click += delegate { ShowDashboard(dashboard); };

            var itemSetup = new ToolStripMenuItem("ASCOM Setup Dialog...");
            itemSetup.Click += delegate
            {
                using (var dlg = new SetupDialogForm())
                {
                    dlg.ShowDialog();
                }
            };

            var itemExit = new ToolStripMenuItem("Exit AstroSense Box");
            itemExit.Click += delegate
            {
                if (HasActiveComClients)
                {
                    DialogResult ans = MessageBox.Show(
                        "An ASCOM client (such as N.I.N.A.) is currently connected to AstroSense Box.\n\n" +
                        "Exiting now will disconnect it and release the USB COM port. Exit anyway?",
                        "Confirm Exit — AstroSense Box",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2);
                    if (ans != DialogResult.Yes) return;
                }
                dashboard.AllowFinalClose();
                Application.ExitThread();
            };

            menu.Items.Add(itemOpen);
            menu.Items.Add(itemSetup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(itemExit);

            var icon = new NotifyIcon
            {
                Text = "AstroSense Box — 10Micron Monitor (ASCOM Local Server)",
                Icon = BuildTrayBadgeIcon(),
                ContextMenuStrip = menu,
                Visible = true
            };
            icon.DoubleClick += delegate { ShowDashboard(dashboard); };
            return icon;
        }

        private static Icon BuildTrayBadgeIcon()
        {
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(exePath))
                {
                    Icon embedded = Icon.ExtractAssociatedIcon(exePath);
                    if (embedded != null) return embedded;
                }
            }
            catch { }

            try
            {
                using (var bmp = new Bitmap(16, 16))
                using (var g = Graphics.FromImage(bmp))
                using (var bg = new SolidBrush(Color.FromArgb(15, 23, 42)))
                using (var ring = new Pen(Color.FromArgb(56, 189, 248), 2f))
                using (var dot = new SolidBrush(Color.FromArgb(74, 222, 128)))
                {
                    g.Clear(Color.Transparent);
                    g.FillEllipse(bg, 1, 1, 14, 14);
                    g.DrawEllipse(ring, 1, 1, 13, 13);
                    g.FillEllipse(dot, 5, 5, 6, 6);
                    IntPtr hIcon = bmp.GetHicon();
                    try
                    {
                        return (Icon)Icon.FromHandle(hIcon).Clone();
                    }
                    finally
                    {
                        DestroyIcon(hIcon);
                    }
                }
            }
            catch
            {
                return SystemIcons.Application;
            }
        }

#if STANDALONE_NO_ASCOM
        private static int RegisterServer(bool quiet)
        {
            if (!quiet)
            {
                MessageBox.Show(
                    "This build is in Standalone Windows Mode (ASCOM Platform was not installed when built).\n\n" +
                    "Install ASCOM Platform 7 (or 6.6) from https://ascom-standards.org/ and re-run AstroSense-Box-Installer-v1.2.1.exe to register ASCOM drivers.",
                    "AstroSense Box — Standalone Mode",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            return 0;
        }

        private static int UnregisterServer(bool quiet)
        {
            return 0;
        }
#else
        private static bool IsAdministrator()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private static int RegisterServer(bool quiet)
        {
            if (!IsAdministrator())
            {
                if (!quiet)
                {
                    MessageBox.Show(
                        "Please run this command from an Administrator Command Prompt:\n\nASCOM.TenMicronReset.Switch.exe /regserver",
                        "Administrator Privileges Required",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
                return 1;
            }

            string exePath = Assembly.GetExecutingAssembly().Location;
            string exeName = System.IO.Path.GetFileName(exePath);

            // Register AppID in both 64-bit and 32-bit registry views with ASCOM standard
            // DCOM settings (RunAs = Interactive User, AuthenticationLevel = 1) so Windows DCOM
            // matches non-elevated ASCOM Diagnostics, N.I.N.A., and 32-bit/64-bit clients cleanly.
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey classes = hklm.CreateSubKey(@"SOFTWARE\Classes"))
                {
                    using (RegistryKey appIdKey = classes.CreateSubKey(@"AppID\" + AppIdGuid))
                    {
                        appIdKey.SetValue(null, Switch.DriverDescription);
                        appIdKey.SetValue("AppID", AppIdGuid);
                        appIdKey.SetValue("AuthenticationLevel", 1, RegistryValueKind.DWord);
                        appIdKey.SetValue("RunAs", "Interactive User", RegistryValueKind.String);
                    }
                    using (RegistryKey exeAppIdKey = classes.CreateSubKey(@"AppID\" + exeName))
                    {
                        exeAppIdKey.SetValue("AppID", AppIdGuid);
                    }
                }
            }

            RegisterSingleDriver(exePath, typeof(Switch), "Switch", Switch.DriverProgId, Switch.DriverDescription);
            RegisterSingleDriver(exePath, typeof(ObservingConditions), "ObservingConditions", ObservingConditions.DriverProgId, ObservingConditions.DriverDescription);

            if (!quiet)
            {
                MessageBox.Show(
                    "Successfully registered BOTH ASCOM drivers in COM and ASCOM Chooser:\n\n" +
                    "1. Switch: " + Switch.DriverProgId + " (" + Switch.DriverDescription + ")\n" +
                    "2. Weather: " + ObservingConditions.DriverProgId + " (" + ObservingConditions.DriverDescription + ")",
                    "Registration Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            return 0;
        }

        private static void RegisterSingleDriver(string exePath, Type driverType, string deviceType, string progId, string desc)
        {
            string clsid = "{" + Marshal.GenerateGuidForType(driverType).ToString().ToUpperInvariant() + "}";

            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey classes = hklm.CreateSubKey(@"SOFTWARE\Classes"))
                {
                    using (RegistryKey clsidKey = classes.CreateSubKey(@"CLSID\" + clsid))
                    {
                        clsidKey.SetValue(null, desc);
                        clsidKey.SetValue("AppID", AppIdGuid);
                        using (RegistryKey ls32 = clsidKey.CreateSubKey("LocalServer32"))
                        {
                            ls32.SetValue(null, "\"" + exePath + "\"");
                        }
                        using (RegistryKey progIdKey = clsidKey.CreateSubKey("ProgID"))
                        {
                            progIdKey.SetValue(null, progId);
                        }
                        using (clsidKey.CreateSubKey("Programmable")) { }
                        using (clsidKey.CreateSubKey(@"Implemented Categories\{62C8FE65-4EBB-45E7-B440-6E39B2CDBF29}")) { }
                    }

                    using (RegistryKey progKey = classes.CreateSubKey(progId))
                    {
                        progKey.SetValue(null, desc);
                        using (RegistryKey clsidSub = progKey.CreateSubKey("CLSID"))
                        {
                            clsidSub.SetValue(null, clsid);
                        }
                    }
                }
            }

            using (var profile = new Profile())
            {
                profile.DeviceType = deviceType;
                profile.Register(progId, desc);
            }
        }

        private static void UnregisterSingleDriver(Type driverType, string deviceType, string progId)
        {
            string clsid = "{" + Marshal.GenerateGuidForType(driverType).ToString().ToUpperInvariant() + "}";
            try
            {
                using (var profile = new Profile())
                {
                    profile.DeviceType = deviceType;
                    profile.Unregister(progId);
                }
            }
            catch { }

            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey classes = hklm.OpenSubKey(@"SOFTWARE\Classes", true))
                {
                    if (classes == null) continue;
                    classes.DeleteSubKeyTree(progId, false);
                    classes.DeleteSubKeyTree(@"CLSID\" + clsid, false);
                }
            }
        }

        private static int UnregisterServer(bool quiet)
        {
            if (!IsAdministrator())
            {
                if (!quiet)
                {
                    MessageBox.Show(
                        "Please run this command from an Administrator Command Prompt:\n\nASCOM.TenMicronReset.Switch.exe /unregserver",
                        "Administrator Privileges Required",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
                return 1;
            }

            string exePath = Assembly.GetExecutingAssembly().Location;
            string exeName = System.IO.Path.GetFileName(exePath);
            UnregisterSingleDriver(typeof(Switch), "Switch", Switch.DriverProgId);
            UnregisterSingleDriver(typeof(ObservingConditions), "ObservingConditions", ObservingConditions.DriverProgId);

            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey classes = hklm.OpenSubKey(@"SOFTWARE\Classes", true))
                {
                    if (classes == null) continue;
                    classes.DeleteSubKeyTree(@"AppID\" + AppIdGuid, false);
                    classes.DeleteSubKeyTree(@"AppID\" + exeName, false);
                }
            }

            if (!quiet)
            {
                MessageBox.Show(
                    "Successfully unregistered " + Switch.DriverProgId + " and " + ObservingConditions.DriverProgId + ".",
                    "Unregistration Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            return 0;
        }
#endif
    }
}
