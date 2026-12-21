using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace QQLightNotify
{
    /// <summary>The settings dashboard. It is created lazily and hidden to the tray on close.</summary>
    public class SettingsWindow
    {
        private readonly AppController _controller;
        private readonly Window _window;
        private readonly TextBlock _statusChipText;
        private readonly TextBlock _statusDescription;
        private readonly Border _statusPill;
        private readonly Ellipse _statusDot;
        private readonly TextBlock _durationValue;
        private readonly Slider _durationSlider;
        private readonly CheckBox _autoStartCheck;
        private readonly CheckBox _pauseCheck;
        private readonly ComboBox _screenCombo;
        private readonly TextBox _xBox;
        private readonly TextBox _yBox;
        private readonly Button _previewButton;
        private readonly Button _reauthorizeButton;
        private readonly Ellipse _accessDot;
        private readonly TextBlock _accessValue;
        private readonly TextBlock _toastValue;
        private readonly TextBlock _qqValue;
        private readonly Border _rootCard;
        private readonly RadioButton[] _presetRadios;

        private List<MonitorInfo> _monitors = new List<MonitorInfo>();
        private bool _loading;
        private bool _closingForExit;
        private bool _hidden;

        public Window Window { get { return _window; } }

        public SettingsWindow(AppController controller)
        {
            _controller = controller;
            _window = XamlHelper.LoadWindow("SettingsWindow.xaml");
            _statusChipText = XamlHelper.Find<TextBlock>(_window, "StatusChipText");
            _statusDescription = XamlHelper.Find<TextBlock>(_window, "StatusDescription");
            _statusPill = XamlHelper.Find<Border>(_window, "StatusPill");
            _statusDot = XamlHelper.Find<Ellipse>(_window, "StatusDot");
            _durationValue = XamlHelper.Find<TextBlock>(_window, "DurationValue");
            _durationSlider = XamlHelper.Find<Slider>(_window, "DurationSlider");
            _autoStartCheck = XamlHelper.Find<CheckBox>(_window, "AutoStartCheck");
            _pauseCheck = XamlHelper.Find<CheckBox>(_window, "PauseCheck");
            _screenCombo = XamlHelper.Find<ComboBox>(_window, "ScreenCombo");
            _xBox = XamlHelper.Find<TextBox>(_window, "XBox");
            _yBox = XamlHelper.Find<TextBox>(_window, "YBox");
            _previewButton = XamlHelper.Find<Button>(_window, "PreviewButton");
            _reauthorizeButton = XamlHelper.Find<Button>(_window, "ReauthorizeButton");
            _accessDot = XamlHelper.Find<Ellipse>(_window, "AccessDot");
            _accessValue = XamlHelper.Find<TextBlock>(_window, "AccessValue");
            _toastValue = XamlHelper.Find<TextBlock>(_window, "ToastValue");
            _qqValue = XamlHelper.Find<TextBlock>(_window, "QQValue");
            _rootCard = XamlHelper.Find<Border>(_window, "RootCard");
            _presetRadios = new[]
            {
                XamlHelper.Find<RadioButton>(_window, "PresetTopLeft"),
                XamlHelper.Find<RadioButton>(_window, "PresetTopRight"),
                XamlHelper.Find<RadioButton>(_window, "PresetBottomLeft"),
                XamlHelper.Find<RadioButton>(_window, "PresetBottomRight"),
                XamlHelper.Find<RadioButton>(_window, "PresetCenter")
            };

            // Fit common small/high-DPI screens; the body scrolls if it is too short.
            Rect work = SystemParameters.WorkArea;
            if (_window.Height > work.Height - 20) _window.Height = Math.Max(480, work.Height - 20);
            if (_window.Width > work.Width - 20) _window.Width = Math.Max(760, work.Width - 20);

            var header = XamlHelper.Find<Grid>(_window, "HeaderArea");
            header.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            XamlHelper.Find<Button>(_window, "MinimizeButton").Click += delegate { _window.WindowState = WindowState.Minimized; };
            XamlHelper.Find<Button>(_window, "CloseButton").Click += delegate { HideToTray(); };
            XamlHelper.Find<Button>(_window, "TestButton").Click += delegate { _controller.ShowTestNotification(); };
            _previewButton.Click += PreviewButton_Click;
            foreach (RadioButton rb in _presetRadios) rb.Checked += Preset_Checked;
            XamlHelper.Find<Button>(_window, "ResetPositionButton").Click += ResetPositionButton_Click;
            _reauthorizeButton.Click += ReauthorizeButton_Click;
            XamlHelper.Find<Button>(_window, "OpenNotifySettingsButton").Click += delegate { EnvironmentProbe.OpenWindowsNotificationSettings(); };
            _durationSlider.ValueChanged += DurationSlider_ValueChanged;
            _autoStartCheck.Checked += AutoStartCheck_Changed;
            _autoStartCheck.Unchecked += AutoStartCheck_Changed;
            _pauseCheck.Checked += PauseCheck_Changed;
            _pauseCheck.Unchecked += PauseCheck_Changed;
            _screenCombo.SelectionChanged += ScreenCombo_SelectionChanged;
            _xBox.LostFocus += PositionBox_LostFocus;
            _yBox.LostFocus += PositionBox_LostFocus;
            _xBox.KeyDown += PositionBox_KeyDown;
            _yBox.KeyDown += PositionBox_KeyDown;

            _window.Closing += Window_Closing;
            _window.Loaded += delegate { RefreshAll(); };
            _window.Activated += delegate { if (!_loading) RefreshEnvironmentOnly(); };
            _window.StateChanged += delegate
            {
                if (_window.WindowState == WindowState.Normal && !_hidden) { RefreshAll(); }
            };
        }

        /// <summary>Shows and focuses the settings dashboard.</summary>
        public void Show()
        {
            _hidden = false;
            if (!_window.IsVisible) _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            RefreshAll();
            _window.Activate();
            _window.Topmost = true;
            _window.Topmost = false;
            _window.Focus();
        }

        public void Activate()
        {
            if (!_window.IsVisible) Show();
            else
            {
                if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
                _window.Activate();
            }
        }

        public void CloseForExit()
        {
            _closingForExit = true;
            try { _window.Close(); } catch { }
        }

        private void HideToTray()
        {
            if (_closingForExit) return;
            _hidden = true;
            _window.Hide();
            _controller.OnSettingsHidden();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_closingForExit) return;
            e.Cancel = true;
            HideToTray();
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is DependencyObject)
            {
                try { _window.DragMove(); } catch { }
            }
        }

        public void RefreshAll()
        {
            if (!_window.IsLoaded) return;
            _loading = true;
            string desiredDevice = _controller.Config.MonitorDevice;
            MonitorInfo selected = _screenCombo.SelectedItem as MonitorInfo;
            if (selected != null && string.IsNullOrEmpty(desiredDevice)) desiredDevice = selected.DeviceName;
            ReloadMonitorsCore(desiredDevice);
            _durationSlider.Value = _controller.Config.DurationSeconds;
            _durationValue.Text = "显示 " + _controller.Config.DurationSeconds + " 秒";
            _autoStartCheck.IsChecked = _controller.Config.AutoStart;
            _pauseCheck.IsChecked = _controller.Config.Paused;
            _loading = false;
            SyncPositionFields();
            UpdatePreviewButton(_controller.Overlay.IsPreviewActive);
            UpdateStatus(_controller.CurrentStatus);
        }

        private void RefreshEnvironmentOnly()
        {
            _controller.RefreshStatus();
            UpdateStatus(_controller.CurrentStatus);
        }

        private void ReloadMonitorsCore(string desiredDevice)
        {
            bool oldLoading = _loading;
            _loading = true;
            _monitors = _controller.RefreshMonitors();
            _screenCombo.Items.Clear();
            int selectedIndex = -1;
            for (int i = 0; i < _monitors.Count; i++)
            {
                _screenCombo.Items.Add(_monitors[i]);
                if (!string.IsNullOrEmpty(desiredDevice) &&
                    string.Equals(_monitors[i].DeviceName, desiredDevice, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIndex = i;
                }
            }
            if (selectedIndex < 0)
            {
                for (int i = 0; i < _monitors.Count; i++)
                {
                    if (_monitors[i].IsPrimary) { selectedIndex = i; break; }
                }
            }
            if (selectedIndex < 0 && _monitors.Count > 0) selectedIndex = 0;
            _screenCombo.SelectedIndex = selectedIndex;
            _loading = oldLoading;
        }

        private MonitorInfo SelectedMonitor
        {
            get
            {
                var m = _screenCombo.SelectedItem as MonitorInfo;
                if (m != null) return m;
                return DisplayService.Primary(_monitors);
            }
        }

        public void SyncPositionFields()
        {
            if (!_window.IsLoaded) return;
            bool oldLoading = _loading;
            _loading = true;
            AppConfig c = _controller.Config;
            SelectMonitorNoEvents(c.MonitorDevice);
            _xBox.Text = c.X == int.MinValue ? "" : c.X.ToString(CultureInfo.InvariantCulture);
            _yBox.Text = c.Y == int.MinValue ? "" : c.Y.ToString(CultureInfo.InvariantCulture);
            SetPresetChecks(c.Preset);
            _loading = oldLoading;
        }

        private void SelectMonitorNoEvents(string deviceName)
        {
            if (_screenCombo.Items.Count == 0) ReloadMonitorsCore(deviceName);
            if (string.IsNullOrEmpty(deviceName)) return;
            for (int i = 0; i < _screenCombo.Items.Count; i++)
            {
                var m = _screenCombo.Items[i] as MonitorInfo;
                if (m != null && string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
                {
                    _screenCombo.SelectedIndex = i;
                    return;
                }
            }
        }

        private void SetPresetChecks(string preset)
        {
            foreach (RadioButton rb in _presetRadios)
            {
                rb.IsChecked = preset != "Custom" && string.Equals(rb.Tag as string, preset, StringComparison.Ordinal);
            }
        }

        public void UpdatePreviewButton(bool previewActive)
        {
            _previewButton.Content = previewActive ? "结束预览" : "预览并拖动";
        }

        public void OnOverlayPositionChanged()
        {
            if (!_window.IsLoaded || _hidden) return;
            _loading = true;
            AppConfig c = _controller.Config;
            SelectMonitorNoEvents(c.MonitorDevice);
            _xBox.Text = c.X.ToString(CultureInfo.InvariantCulture);
            _yBox.Text = c.Y.ToString(CultureInfo.InvariantCulture);
            SetPresetChecks(c.Preset);
            _loading = false;
        }

        private void ScreenCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            MonitorInfo m = SelectedMonitor;
            if (m == null) return;
            _controller.StartPreviewIfNotActive();
            string preset = _controller.Config.Preset;
            if (preset == "Custom" || string.IsNullOrEmpty(preset)) preset = "TopRight";
            _controller.ApplyPreset(preset, m);
            SyncPositionFields();
        }

        private void Preset_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var rb = sender as RadioButton;
            if (rb == null) return;
            _controller.StartPreviewIfNotActive();
            _controller.ApplyPreset(rb.Tag as string, SelectedMonitor);
            SyncPositionFields();
        }

        private void ResetPositionButton_Click(object sender, RoutedEventArgs e)
        {
            _controller.StartPreviewIfNotActive();
            _controller.ResetPositionToDefault();
            _loading = true;
            _durationSlider.Value = _controller.Config.DurationSeconds;
            _autoStartCheck.IsChecked = _controller.Config.AutoStart;
            _pauseCheck.IsChecked = _controller.Config.Paused;
            _loading = false;
            SyncPositionFields();
        }

        private void PositionBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                ApplyTypedPosition();
                // Remove focus so the typed value is visibly committed.
                Keyboard.ClearFocus();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                SyncPositionFields();
                Keyboard.ClearFocus();
            }
        }

        private void PositionBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            ApplyTypedPosition();
        }

        private void ApplyTypedPosition()
        {
            if (_loading) return;
            int x, y;
            if (!int.TryParse(_xBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ||
                !int.TryParse(_yBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out y))
            {
                SyncPositionFields();
                return;
            }
            MonitorInfo monitor = SelectedMonitor;
            if (monitor == null) return;
            if (_controller.Config.X == x && _controller.Config.Y == y &&
                string.Equals(_controller.Config.MonitorDevice, monitor.DeviceName, StringComparison.OrdinalIgnoreCase))
            {
                SyncPositionFields();
                return;
            }
            _controller.StartPreviewIfNotActive();
            _controller.ApplyTypedPosition(x, y, monitor);
            SyncPositionFields();
        }

        private void DurationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading) return;
            int sec = (int)Math.Round(e.NewValue);
            _durationValue.Text = "显示 " + sec + " 秒";
            _controller.SetDurationSeconds(sec);
        }

        private void AutoStartCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool wanted = _autoStartCheck.IsChecked == true;
            if (wanted == _controller.Config.AutoStart) return;
            if (!_controller.SetAutoStart(wanted))
            {
                _loading = true;
                _autoStartCheck.IsChecked = _controller.Config.AutoStart;
                _loading = false;
                AppController.ShowNotice(_window, "无法修改开机启动设置，请检查系统权限后重试。", "QQ 轻提醒");
            }
        }

        private void PauseCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool wanted = _pauseCheck.IsChecked == true;
            if (wanted != _controller.Config.Paused) _controller.SetPaused(wanted);
        }

        private void PreviewButton_Click(object sender, RoutedEventArgs e)
        {
            if (_controller.Overlay.IsPreviewActive) _controller.StopPreview();
            else _controller.StartPreview();
        }

        private async void ReauthorizeButton_Click(object sender, RoutedEventArgs e)
        {
            _reauthorizeButton.IsEnabled = false;
            try { await _controller.RequestAccessFromSettingsAsync(); }
            finally { _reauthorizeButton.IsEnabled = true; RefreshAll(); }
        }

        public void UpdateStatus(StatusSnapshot s)
        {
            if (s == null) return;
            _statusChipText.Text = s.ChipText;
            _statusDescription.Text = s.Description;
            string bg, dot, fg;
            switch (s.State)
            {
                case OverallState.Listening:
                    bg = "#E1F7EB"; dot = "#10A86A"; fg = "#177B5B"; break;
                case OverallState.Paused:
                    bg = "#E9EEF5"; dot = "#8B9AAE"; fg = "#526680"; break;
                case OverallState.Starting:
                case OverallState.WaitingForAccess:
                    bg = "#EAF4FF"; dot = "#3A8BFF"; fg = "#216ED6"; break;
                case OverallState.ChannelError:
                    bg = "#FFEAE8"; dot = "#E25A4E"; fg = "#A6382F"; break;
                default:
                    bg = "#FFF1D9"; dot = "#E29A20"; fg = "#92610B"; break;
            }
            _statusPill.Background = (Brush)new BrushConverter().ConvertFromString(bg);
            _statusDot.Fill = (Brush)new BrushConverter().ConvertFromString(dot);
            _statusChipText.Foreground = (Brush)new BrushConverter().ConvertFromString(fg);
            _accessValue.Text = s.AccessText ?? "通知访问";
            _toastValue.Text = s.ToastText ?? "系统通知";
            _qqValue.Text = s.QQText ?? "QQ";
            _accessDot.Fill = (Brush)new BrushConverter().ConvertFromString(s.AccessAllowed ? "#10A86A" : "#E29A20");
            _reauthorizeButton.IsEnabled = !s.AccessAllowed;
            _reauthorizeButton.ToolTip = s.AccessAllowed ? "通知访问已获允许" : "重新向 Windows 请求通知访问权限";
        }

        public void SaveSnapshot(string path)
        {
            int w = (int)Math.Ceiling(_window.ActualWidth * GetDpiScale());
            int h = (int)Math.Ceiling(_window.ActualHeight * GetDpiScale());
            _controller.ExportVisualPng(_window, path, w, h);
        }

        private double GetDpiScale()
        {
            try
            {
                DpiScale d = VisualTreeHelper.GetDpi(_window);
                return d.DpiScaleX > 0.1 ? d.DpiScaleX : 1.0;
            }
            catch { return 1.0; }
        }
    }
}
