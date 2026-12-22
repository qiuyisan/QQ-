using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Windows.UI.Notifications.Management;

namespace QQLightNotify
{
    public class AppController
    {
        public AppConfig Config { get; private set; }
        public OverlayWindow Overlay { get; private set; }
        public StatusSnapshot CurrentStatus { get; private set; }
        public bool IsExiting { get { return _exiting; } }

        private NotificationMonitor _monitor;
        private SettingsWindow _settingsWindow;
        private Forms.NotifyIcon _tray;
        private Forms.ToolStripMenuItem _pauseMenuItem;
        private Forms.ToolStripMenuItem _autoStartMenuItem;
        private Drawing.Icon _trayIcon;
        private Stream _trayIconStream;
        private DispatcherTimer _statusTimer;
        private List<MonitorInfo> _monitors = new List<MonitorInfo>();
        private string _statusSignature = "";
        private bool _exiting;
        private static readonly uint ProbeMessage = NativeMethods.RegisterWindowMessage("QQLightNotify.Discover.v1" + InstanceNaming.Suffix);
        private const long ProbeMagic = 0x514C4E31L;
        private const long ProbeAck = 0x514C4E32L;
        private const long CopyDataTag = 0x514C4E33L;
        private readonly bool _startInBackground;
        private readonly string _startupTestSender;
        private readonly string _startupTestMessage;
        private readonly string _renderDemoDirectory;

        public AppController(bool startInBackground, string startupTestSender, string startupTestMessage, string renderDemoDirectory)
        {
            _startInBackground = startInBackground;
            _startupTestSender = startupTestSender;
            _startupTestMessage = startupTestMessage;
            _renderDemoDirectory = renderDemoDirectory;
            Config = ConfigStore.Load();
        }

        public void Start()
        {
            _monitors = DisplayService.GetMonitors();

            // Keep the auto-start registration and the saved setting in sync.
            bool runEntry = StartupManager.IsEnabled();
            if (Config.AutoStart && !runEntry) Config.AutoStart = false;
            if (!Config.AutoStart && runEntry) Config.AutoStart = true;
            if (Config.AutoStart) StartupManager.SetEnabled(true);
            ConfigStore.Save(Config);

            Overlay = new OverlayWindow(this);
            Overlay.PreviewStateChanged += OnPreviewStateChanged;
            EnsureValidSavedPosition();
            InitializeTray();

            _monitor = new NotificationMonitor();
            _monitor.NotificationArrived += OnNotificationArrived;
            _monitor.StateChanged += OnMonitorStateChanged;

            _statusTimer = new DispatcherTimer();
            _statusTimer.Interval = TimeSpan.FromSeconds(2);
            _statusTimer.Tick += delegate { RefreshStatus(); };
            _statusTimer.Start();
            RefreshStatus();

            if (!string.IsNullOrEmpty(_renderDemoDirectory))
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(async delegate { await RunRenderDemoAsync(_renderDemoDirectory); }));
            }
            else if (_startupTestMessage != null)
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate { ShowTestNotification(_startupTestSender, _startupTestMessage); }));
            }
            else if (!_startInBackground)
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(ShowSettings));
            }

            Application.Current.Dispatcher.BeginInvoke(new Action(async delegate { await InitializeMonitorAsync(); }));
            InstallCommandHook();
            Log.Info("Application started. Version=1.0.1.");
        }

        private void EnsureValidSavedPosition()
        {
            int w, h;
            Overlay.GetPhysicalSize(out w, out h);
            MonitorInfo monitor;
            Drawing.Point pos = PositionHelper.ResolvePosition(Config, _monitors, w, h, out monitor);
            bool changed = false;
            if (Config.X == int.MinValue || Config.Y == int.MinValue)
            {
                Config.X = pos.X;
                Config.Y = pos.Y;
                if (Config.Preset == "Custom") Config.Preset = "TopRight";
                changed = true;
            }
            string monitorName = monitor != null ? monitor.DeviceName : "";
            if (!string.Equals(Config.MonitorDevice, monitorName, StringComparison.OrdinalIgnoreCase))
            {
                Config.MonitorDevice = monitorName;
                changed = true;
            }
            // Re-clamp after a resolution/monitor change, or if a hand-edited
            // custom position is no longer inside the working area.
            if (Config.X != pos.X || Config.Y != pos.Y)
            {
                Config.X = pos.X;
                Config.Y = pos.Y;
                changed = true;
            }
            if (changed) ConfigStore.Save(Config);
        }

        private async Task InitializeMonitorAsync()
        {
            bool autoRequest = !Config.HasRequestedAccess;
            if (autoRequest)
            {
                Config.HasRequestedAccess = true;
                ConfigStore.Save(Config);
            }
            try { await _monitor.InitializeAsync(autoRequest); }
            catch (Exception ex) { Log.Error("Monitor initialization failed", ex); }
            RefreshStatus();
            if (_settingsWindow != null) _settingsWindow.RefreshAll();
        }

        private void InitializeTray()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                _trayIconStream = asm.GetManifestResourceStream("app.ico");
                if (_trayIconStream != null) _trayIcon = new Drawing.Icon(_trayIconStream);
                else _trayIcon = Drawing.Icon.ExtractAssociatedIcon(AppPaths.ExecutablePath);
            }
            catch (Exception ex)
            {
                Log.Error("Tray icon could not be loaded", ex);
            }

            _tray = new Forms.NotifyIcon();
            _tray.Icon = _trayIcon;
            _tray.Text = "QQ 轻提醒";
            _tray.Visible = true;

            var menu = new Forms.ContextMenuStrip();
            var openItem = new Forms.ToolStripMenuItem("打开设置");
            openItem.Font = new Drawing.Font(openItem.Font, Drawing.FontStyle.Bold);
            openItem.Click += delegate { ShowSettings(); };
            var previewItem = new Forms.ToolStripMenuItem("预览并调整位置");
            previewItem.Click += delegate
            {
                ShowSettings();
                StartPreviewIfNotActive();
            };
            _pauseMenuItem = new Forms.ToolStripMenuItem("暂停提醒");
            _pauseMenuItem.Click += delegate { SetPaused(!Config.Paused); };
            _autoStartMenuItem = new Forms.ToolStripMenuItem("开机自动启动");
            _autoStartMenuItem.Click += delegate
            {
                if (!SetAutoStart(!Config.AutoStart)) ShowNotice(null, "无法修改开机启动设置，请检查系统权限后重试。", "QQ 轻提醒");
            };
            var exitItem = new Forms.ToolStripMenuItem("退出 QQ 轻提醒");
            exitItem.Click += delegate { ExitApplication(); };

            menu.Items.Add(openItem);
            menu.Items.Add(previewItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_pauseMenuItem);
            menu.Items.Add(_autoStartMenuItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);
            menu.Opening += delegate
            {
                _pauseMenuItem.Checked = Config.Paused;
                _autoStartMenuItem.Checked = Config.AutoStart;
            };
            _tray.ContextMenuStrip = menu;
            _tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left) ShowSettings();
            };
        }

        public List<MonitorInfo> RefreshMonitors()
        {
            _monitors = DisplayService.GetMonitors();
            return _monitors;
        }

        private void OnPreviewStateChanged(bool active)
        {
            if (_settingsWindow != null) _settingsWindow.UpdatePreviewButton(active);
        }

        private void OnNotificationArrived(NotificationItem item)
        {
            if (_exiting || Config.Paused) return;
            Overlay.Enqueue(item);
        }

        private void OnMonitorStateChanged(MonitorState state)
        {
            if (_exiting) return;
            RefreshStatus();
        }

        private static string AccessLabel(UserNotificationListenerAccessStatus status, out bool allowed)
        {
            allowed = status == UserNotificationListenerAccessStatus.Allowed;
            switch (status)
            {
                case UserNotificationListenerAccessStatus.Allowed: return "通知访问 已允许";
                case UserNotificationListenerAccessStatus.Denied: return "通知访问 已拒绝";
                default: return "通知访问 未授权";
            }
        }

        private StatusSnapshot BuildStatus()
        {
            MonitorState ms = _monitor != null ? _monitor.Snapshot() : new MonitorState();
            bool toastEnabled = EnvironmentProbe.IsSystemToastEnabled();
            bool qqToastEnabled = EnvironmentProbe.IsQQToastEnabled();
            bool qqRunning = EnvironmentProbe.IsQQRunning();
            bool accessAllowed;
            string accessText = AccessLabel(ms.Access, out accessAllowed);

            var s = new StatusSnapshot();
            s.AccessText = accessText;
            s.ToastText = toastEnabled ? "系统通知 已开启" : "系统通知 已关闭";
            s.QQText = qqRunning ? "QQ 运行中" : "QQ 未运行";
            s.AccessAllowed = accessAllowed;
            s.ErrorDetail = ms.ErrorMessage;
            s.UpdatedAt = DateTime.Now;

            if (Config.Paused)
            {
                s.State = OverallState.Paused; s.ChipText = "已暂停";
                s.Description = "提醒已暂停。重新开启后会恢复浮窗，不会补发暂停期间的消息。";
            }
            else if (!ms.IsInitialized && string.IsNullOrEmpty(ms.ErrorMessage))
            {
                s.State = OverallState.Starting; s.ChipText = "正在启动";
                s.Description = "正在连接 Windows 通知服务，请稍候。";
            }
            else if (ms.Access == UserNotificationListenerAccessStatus.Denied)
            {
                s.State = OverallState.NeedsAccess; s.ChipText = "需要授权";
                s.Description = "Windows 未允许本应用读取通知。点击「重新授权」，并在系统提示中允许通知访问。";
            }
            else if (ms.Access != UserNotificationListenerAccessStatus.Allowed)
            {
                s.State = OverallState.WaitingForAccess; s.ChipText = "等待授权";
                s.Description = "请允许本应用读取 Windows 通知。授权后只处理来自 QQ 的通知。";
            }
            else if (!string.IsNullOrEmpty(ms.ErrorMessage))
            {
                s.State = OverallState.ChannelError; s.ChipText = "读取异常";
                s.Description = "暂时无法读取系统通知，程序会自动重试。请确认 QQ 和 Windows 通知服务正常。";
            }
            else if (!toastEnabled)
            {
                s.State = OverallState.SystemNotificationsDisabled; s.ChipText = "系统通知已关闭";
                s.Description = "Windows 通知总开关目前关闭。请打开通知设置并允许 QQ 显示通知，否则不会出现浮窗。";
            }
            else if (!qqToastEnabled)
            {
                s.State = OverallState.QQNotificationsDisabled; s.ChipText = "QQ 通知已关闭";
                s.Description = "Windows 中的 QQ 通知开关已关闭。请在系统通知设置中允许 QQ 发送通知。";
            }
            else if (!qqRunning)
            {
                s.State = OverallState.QQNotRunning; s.ChipText = "等待 QQ 启动";
                s.Description = "QQ 尚未运行。请登录 QQ 并保持它在后台运行，无需打开聊天窗口。";
            }
            else
            {
                s.State = OverallState.Listening; s.ChipText = "正在监听";
                s.Description = "QQ 有新消息时会自动弹出浮窗，不用打开聊天窗口。";
            }
            return s;
        }

        public void RefreshStatus()
        {
            if (_exiting) return;
            StatusSnapshot s = BuildStatus();
            string sig = s.State + "|" + s.ChipText + "|" + s.Description + "|" +
                         s.AccessText + "|" + s.ToastText + "|" + s.QQText + "|" + s.AccessAllowed;
            CurrentStatus = s;
            if (sig == _statusSignature) return;
            _statusSignature = sig;
            if (_settingsWindow != null) _settingsWindow.UpdateStatus(s);
            if (_tray != null) _tray.Text = "QQ 轻提醒 · " + s.ChipText;
        }

        public void ShowSettings()
        {
            if (_exiting) return;
            if (_settingsWindow == null) _settingsWindow = new SettingsWindow(this);
            RefreshStatus();
            _settingsWindow.UpdateStatus(CurrentStatus);
            _settingsWindow.Show();
        }

        public void OnSettingsHidden()
        {
            if (Overlay != null && Overlay.IsPreviewActive) Overlay.StopPreview();
        }

        private T FindNamed<T>(string name) where T : class
        {
            return _settingsWindow != null ? _settingsWindow.Window.FindName(name) as T : null;
        }

        public void StartPreviewIfNotActive()
        {
            if (_exiting || Overlay == null) return;
            if (!Overlay.IsPreviewActive) Overlay.ShowPreview();
        }

        public void StartPreview()
        {
            if (_exiting || Overlay == null) return;
            Overlay.ShowPreview();
        }

        public void StopPreview()
        {
            if (Overlay != null) Overlay.StopPreview();
        }

        private void SaveConfig()
        {
            ConfigStore.Save(Config);
        }

        public void ApplyPreset(string preset, MonitorInfo monitor)
        {
            if (monitor == null) monitor = DisplayService.Primary(RefreshMonitors());
            if (monitor == null) return;
            if (string.IsNullOrEmpty(preset) || (preset != "TopLeft" && preset != "TopRight" &&
                preset != "BottomLeft" && preset != "BottomRight" && preset != "Center")) preset = "TopRight";
            int w, h;
            Overlay.GetPhysicalSize(out w, out h);
            Drawing.Point p = PositionHelper.ComputePreset(monitor, preset, w, h, PositionHelper.DefaultMargin);
            Config.MonitorDevice = monitor.DeviceName;
            Config.Preset = preset;
            Config.X = p.X;
            Config.Y = p.Y;
            SaveConfig();
            if (Overlay.IsPreviewActive) Overlay.RefreshVisiblePosition();
            if (_settingsWindow != null) _settingsWindow.SyncPositionFields();
        }

        public void ApplyTypedPosition(int x, int y, MonitorInfo monitor)
        {
            if (monitor == null) monitor = DisplayService.Primary(RefreshMonitors());
            if (monitor == null) return;
            int w, h;
            Overlay.GetPhysicalSize(out w, out h);
            Drawing.Point p = PositionHelper.ClampWithMargin(x, y, w, h, monitor.WorkArea, 0);
            Config.MonitorDevice = monitor.DeviceName;
            Config.Preset = "Custom";
            Config.X = p.X;
            Config.Y = p.Y;
            SaveConfig();
            if (Overlay.IsPreviewActive) Overlay.RefreshVisiblePosition();
            if (_settingsWindow != null) _settingsWindow.SyncPositionFields();
        }

        public void ResetPositionToDefault()
        {
            MonitorInfo primary = DisplayService.Primary(RefreshMonitors());
            ApplyPreset("TopRight", primary);
        }

        public void OnOverlayMoved(int x, int y, string monitorDevice)
        {
            Config.X = x;
            Config.Y = y;
            Config.MonitorDevice = monitorDevice ?? "";
            Config.Preset = "Custom";
            SaveConfig();
            if (_settingsWindow != null) _settingsWindow.OnOverlayPositionChanged();
        }

        public void SetDurationSeconds(int seconds)
        {
            if (seconds < 3) seconds = 3;
            if (seconds > 15) seconds = 15;
            if (Config.DurationSeconds == seconds) return;
            Config.DurationSeconds = seconds;
            SaveConfig();
        }

        public bool SetAutoStart(bool wanted)
        {
            if (!StartupManager.SetEnabled(wanted))
            {
                RefreshStatus();
                return false;
            }
            Config.AutoStart = wanted;
            SaveConfig();
            if (_settingsWindow != null) _settingsWindow.RefreshAll();
            RefreshStatus();
            return true;
        }

        public void SetPaused(bool paused)
        {
            if (Config.Paused == paused) return;
            Config.Paused = paused;
            SaveConfig();
            if (paused)
            {
                if (Overlay != null) Overlay.ClearForPause();
            }
            if (_settingsWindow != null) _settingsWindow.RefreshAll();
            RefreshStatus();
            Log.Info("Reminders paused state changed to " + paused + ".");
        }

        public void ShowTestNotification()
        {
            ShowTestNotification("测试发送者", "这是一条测试消息，用来确认浮窗会按十个字截断显示。");
        }

        public void ShowTestNotification(string sender, string message)
        {
            if (_exiting || Overlay == null) return;
            if (string.IsNullOrWhiteSpace(sender)) sender = "测试发送者";
            if (string.IsNullOrWhiteSpace(message)) message = "这是一条测试消息，用来确认浮窗会按十个字截断显示。";
            ParsedNotification parsed = NotificationParser.Parse(new[] { sender, message });
            var item = new NotificationItem();
            item.IsTest = true;
            item.Id = "local-test";
            item.Key = "local-test-" + Guid.NewGuid().ToString("N");
            item.Sender = parsed.Sender;
            item.Message = parsed.Message;
            item.FullMessage = parsed.FullMessage;
            item.CreatedAt = DateTimeOffset.Now;
            Overlay.ShowTestNow(item);
        }

        public async Task RequestAccessFromSettingsAsync()
        {
            if (_monitor == null) return;
            await _monitor.RequestAccessAsync();
            RefreshStatus();
        }

        public void ShowLogFolder()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppPaths.DataDirectory + "\"") { UseShellExecute = true });
            }
            catch (Exception ex) { Log.Error("Could not open data folder", ex); }
        }

        public static void ShowNotice(Window owner, string message, string title)
        {
            try
            {
                if (owner != null && owner.IsVisible)
                    MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch { }
        }

        // ---------- Single-instance messaging (WM_COPYDATA, no named pipe required) ----------

        public static bool SendCommand(string command)
        {
            try
            {
                IntPtr target = IntPtr.Zero;
                for (int attempt = 0; attempt < 10 && target == IntPtr.Zero; attempt++)
                {
                    NativeMethods.EnumWindowsProc callback = delegate(IntPtr hWnd, IntPtr lParam)
                    {
                        IntPtr result;
                        IntPtr ok = NativeMethods.SendMessageTimeout(hWnd, ProbeMessage,
                            new IntPtr(ProbeMagic), IntPtr.Zero, NativeMethods.SMTO_ABORTIFHUNG, 250, out result);
                        if (ok != IntPtr.Zero && result.ToInt64() == ProbeAck)
                        {
                            target = hWnd;
                            return false;
                        }
                        return true;
                    };
                    NativeMethods.EnumWindows(callback, IntPtr.Zero);
                    GC.KeepAlive(callback);
                    if (target == IntPtr.Zero) Thread.Sleep(150);
                }
                if (target == IntPtr.Zero) return false;

                byte[] bytes = Encoding.UTF8.GetBytes(command ?? "");
                GCHandle pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    var cds = new NativeMethods.COPYDATASTRUCT();
                    cds.dwData = new IntPtr(CopyDataTag);
                    cds.cbData = bytes.Length;
                    cds.lpData = pin.AddrOfPinnedObject();
                    IntPtr result;
                    IntPtr ok = NativeMethods.SendMessageTimeout(target, NativeMethods.WM_COPYDATA,
                        IntPtr.Zero, ref cds, NativeMethods.SMTO_ABORTIFHUNG, 1500, out result);
                    return ok != IntPtr.Zero;
                }
                finally { pin.Free(); }
            }
            catch (Exception ex)
            {
                Log.Error("Could not send a command to the running instance", ex);
                return false;
            }
        }

        private void InstallCommandHook()
        {
            try
            {
                Overlay.AddMessageHook(CommandWndProc);
                Log.Info("Single-instance message hook installed.");
            }
            catch (Exception ex) { Log.Error("Could not install single-instance message hook", ex); }
        }

        private IntPtr CommandWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if ((uint)msg == ProbeMessage && wParam.ToInt64() == ProbeMagic)
            {
                handled = true;
                return new IntPtr(ProbeAck);
            }
            if ((uint)msg == NativeMethods.WM_COPYDATA && lParam != IntPtr.Zero)
            {
                var cds = (NativeMethods.COPYDATASTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.COPYDATASTRUCT));
                if (cds.dwData.ToInt64() == CopyDataTag && cds.cbData > 0 && cds.lpData != IntPtr.Zero)
                {
                    handled = true;
                    try
                    {
                        byte[] bytes = new byte[cds.cbData];
                        Marshal.Copy(cds.lpData, bytes, 0, cds.cbData);
                        string command = Encoding.UTF8.GetString(bytes);
                        Log.Info("A command was received from a second launch.");
                        if (Application.Current.Dispatcher.CheckAccess()) HandleCommand(command);
                        else
                        {
                            var ignored = Application.Current.Dispatcher.BeginInvoke(
                                new Action(delegate { HandleCommand(command); }));
                        }
                    }
                    catch (Exception ex) { Log.Error("Could not read a command from a second launch", ex); }
                    return new IntPtr(1);
                }
            }
            return IntPtr.Zero;
        }

        private void HandleCommand(string command)
        {
            if (_exiting || string.IsNullOrEmpty(command)) return;
            string[] parts = command.Split('\t');
            if (parts[0] == "SHOW_SETTINGS")
            {
                ShowSettings();
            }
            else if (parts[0] == "TEST")
            {
                string sender = parts.Length > 1 ? DecodeBase64(parts[1]) : "";
                string message = parts.Length > 2 ? DecodeBase64(parts[2]) : "";
                ShowTestNotification(sender, message);
            }
        }

        public static string EncodeBase64(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static string DecodeBase64(string value)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(value ?? "")); }
            catch { return ""; }
        }

        // ---------- Visual export for previews and QA ----------

        public void ExportVisualPng(Window window, string path, int pixelWidth, int pixelHeight)
        {
            try
            {
                window.UpdateLayout();
                double scale = 1.0;
                try { scale = VisualTreeHelper.GetDpi(window).DpiScaleX; } catch { }
                if (scale < 0.1) scale = 1.0;
                pixelWidth = Math.Max(1, pixelWidth);
                pixelHeight = Math.Max(1, pixelHeight);
                var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96.0 * scale, 96.0 * scale, PixelFormats.Pbgra32);
                bitmap.Render(window);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (FileStream fs = File.Create(path)) encoder.Save(fs);
                Log.Info("Preview snapshot exported.");
            }
            catch (Exception ex)
            {
                Log.Error("Preview snapshot export failed", ex);
            }
        }

        private async Task RunRenderDemoAsync(string directory)
        {
            try
            {
                ShowSettings();
                await Task.Delay(900);
                StartPreview();
                await Task.Delay(700);
                string overlayPath = Path.Combine(directory, "overlay.png");
                string settingsPath = Path.Combine(directory, "settings.png");
                Overlay.SaveSnapshot(overlayPath);
                if (_settingsWindow != null) _settingsWindow.SaveSnapshot(settingsPath);
                await Task.Delay(200);
                ShowTestNotification("张小雨", "今晚七点老地方见，记得带伞哦。");
                await Task.Delay(450);
                Overlay.SaveSnapshot(Path.Combine(directory, "overlay-test.png"));
                await Task.Delay(200);
            }
            catch (Exception ex) { Log.Error("Render demo failed", ex); }
            finally { ExitApplication(); }
        }

        public void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            Log.Info("Application is exiting.");
            try { if (_statusTimer != null) _statusTimer.Stop(); } catch { }
            try { if (_monitor != null) _monitor.Dispose(); } catch { }
            try { ConfigStore.Save(Config); } catch { }
            try { if (_settingsWindow != null) _settingsWindow.CloseForExit(); } catch { }
            try { if (Overlay != null) Overlay.CloseOverlay(); } catch { }
            try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
            try { if (_trayIcon != null) _trayIcon.Dispose(); } catch { }
            try { if (_trayIconStream != null) _trayIconStream.Dispose(); } catch { }
            try { Application.Current.Shutdown(); } catch { }
        }
    }
}
