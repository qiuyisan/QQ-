using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QQLightNotify
{
    /// <summary>The layered, topmost, non-activating notification card.</summary>
    public class OverlayWindow
    {
        public const double LogicalWidth = 420;
        public const double LogicalHeight = 152;

        private readonly AppController _controller;
        private readonly Window _window;
        private readonly Border _card;
        private readonly TextBlock _senderText;
        private readonly TextBlock _messageText;
        private readonly TextBlock _avatarText;
        private readonly TextBlock _sublineText;
        private readonly Border _progressHost;
        private readonly ScaleTransform _progressScale;
        private readonly TranslateTransform _slideTransform;
        private readonly DispatcherTimer _tickTimer;
        private readonly Queue<NotificationItem> _queue = new Queue<NotificationItem>();
        private readonly Random _random = new Random();

        private NotificationItem _current;
        private DateTime _shownAt;
        private TimeSpan _duration;
        private bool _showing;
        private bool _previewMode;
        private bool _dragging;
        private bool _closed;
        private bool _allowClose;
        private int _transition;
        private double _dpiScale = 1.0;
        private IntPtr _handle = IntPtr.Zero;

        private static readonly SolidColorBrush NormalSubline = MakeBrush(0xFF8EB3E6);
        private static readonly SolidColorBrush TestSubline = MakeBrush(0xFFA9D9FF);

        public event Action<bool> PreviewStateChanged;
        public bool IsPreviewActive { get { return _previewMode; } }
        public IntPtr WindowHandle { get { return _handle; } }

        public void AddMessageHook(HwndSourceHook hook)
        {
            if (_handle == IntPtr.Zero) _handle = new WindowInteropHelper(_window).EnsureHandle();
            HwndSource source = HwndSource.FromHwnd(_handle);
            if (source == null) throw new InvalidOperationException("Overlay message source is unavailable.");
            source.AddHook(hook);
        }

        public OverlayWindow(AppController controller)
        {
            _controller = controller;
            _window = XamlHelper.LoadWindow("OverlayWindow.xaml");
            _card = XamlHelper.Find<Border>(_window, "Card");
            _senderText = XamlHelper.Find<TextBlock>(_window, "SenderText");
            _messageText = XamlHelper.Find<TextBlock>(_window, "MessageText");
            _avatarText = XamlHelper.Find<TextBlock>(_window, "AvatarText");
            _sublineText = XamlHelper.Find<TextBlock>(_window, "SublineText");
            _progressHost = XamlHelper.Find<Border>(_window, "ProgressHost");
            _progressScale = XamlHelper.Find<ScaleTransform>(_window, "ProgressScale");
            _slideTransform = XamlHelper.Find<TranslateTransform>(_window, "SlideTransform");

            _tickTimer = new DispatcherTimer(DispatcherPriority.Render);
            _tickTimer.Interval = TimeSpan.FromMilliseconds(50);
            _tickTimer.Tick += TickTimer_Tick;

            _card.MouseLeftButtonDown += Card_MouseLeftButtonDown;
            _window.Closing += Window_Closing;
            _window.SourceInitialized += Window_SourceInitialized;
            _window.Loaded += Window_Loaded;

            // Creating the handle now lets us set the tool-window style before first paint.
            var helper = new WindowInteropHelper(_window);
            _handle = helper.EnsureHandle();
            ApplyWindowStyles();
            UpdateDpiScale();
        }

        private static SolidColorBrush MakeBrush(uint argb)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            b.Freeze();
            return b;
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            _handle = new WindowInteropHelper(_window).Handle;
            ApplyWindowStyles();
            UpdateDpiScale();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateDpiScale();
        }

        private void ApplyWindowStyles()
        {
            if (_handle == IntPtr.Zero) return;
            long ex = NativeMethods.GetWindowLongPtr(_handle, NativeMethods.GWL_EXSTYLE).ToInt64();
            ex |= NativeMethods.WS_EX_TOOLWINDOW;
            NativeMethods.SetWindowLongPtr(_handle, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
        }

        private void UpdateDpiScale()
        {
            try
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(_window);
                if (dpi.DpiScaleX > 0.1) _dpiScale = dpi.DpiScaleX;
            }
            catch { _dpiScale = 1.0; }
        }

        private void GetPixelSize(out int width, out int height)
        {
            width = Math.Max(1, (int)Math.Round(LogicalWidth * _dpiScale));
            height = Math.Max(1, (int)Math.Round(LogicalHeight * _dpiScale));
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose) e.Cancel = true;
        }

        /// <summary>Shows a real notification in FIFO order.</summary>
        public void Enqueue(NotificationItem item)
        {
            if (_closed || item == null) return;
            _queue.Enqueue(item);
            while (_queue.Count > 8) _queue.Dequeue();
            if (!_showing && !_previewMode) ShowNext();
        }

        /// <summary>Adds an explicitly requested test reminder at the front of the queue.</summary>
        public void ShowTestNow(NotificationItem item)
        {
            if (_closed || item == null) return;
            if (_previewMode)
            {
                _previewMode = false;
                RaisePreviewStateChanged();
            }
            // Keep both a currently displayed real item and all queued items.
            var rest = new List<NotificationItem>();
            if (_showing && _current != null) rest.Add(_current);
            rest.AddRange(_queue.ToArray());
            _queue.Clear();
            _queue.Enqueue(item);
            for (int i = 0; i < rest.Count && i < 8; i++) _queue.Enqueue(rest[i]);
            ShowNext();
        }

        public void ShowPreview()
        {
            if (_closed || _previewMode) return;
            // Do not lose an item that was on screen when entering preview mode.
            if (_showing && _current != null)
            {
                var rest = new List<NotificationItem>();
                rest.Add(_current);
                rest.AddRange(_queue.ToArray());
                _queue.Clear();
                for (int i = 0; i < rest.Count && i < 8; i++) _queue.Enqueue(rest[i]);
            }
            _previewMode = true;
            RaisePreviewStateChanged();
            _tickTimer.Stop();
            _current = null;
            _showing = true;
            RenderPreview();
            ShowWindowAtSavedPosition();
            _progressScale.ScaleX = 1;
            FadeIn();
        }

        public void GetPhysicalSize(out int width, out int height)
        {
            UpdateDpiScale();
            GetPixelSize(out width, out height);
        }

        public void RefreshVisiblePosition()
        {
            if (_closed || !_window.IsVisible) return;
            ShowWindowAtSavedPosition();
        }

        public void StopPreview()
        {
            if (_closed || !_previewMode) return;
            _previewMode = false;
            _current = null;
            _tickTimer.Stop();
            RaisePreviewStateChanged();
            if (_queue.Count > 0 && !_controller.Config.Paused) ShowNext();
            else
            {
                _showing = false;
                FadeOutAndHide();
            }
        }

        public void ClearForPause()
        {
            if (_closed) return;
            _queue.Clear();
            _current = null;
            _tickTimer.Stop();
            bool wasPreview = _previewMode;
            _previewMode = false;
            if (wasPreview) RaisePreviewStateChanged();
            if (_showing || _window.IsVisible) FadeOutAndHide();
            _showing = false;
        }

        public void CloseOverlay()
        {
            if (_closed) return;
            _closed = true;
            _transition++;
            _tickTimer.Stop();
            _allowClose = true;
            try { _window.BeginAnimation(Window.OpacityProperty, null); _window.Close(); }
            catch { }
        }

        private void RaisePreviewStateChanged()
        {
            var handler = PreviewStateChanged;
            if (handler != null) handler(_previewMode);
        }

        private void RenderPreview()
        {
            _senderText.Text = "小雨";
            _messageText.Text = TextProcessing.BuildPreview("今晚七点老地方见，不要迟到啦！", TextProcessing.PreviewLimit);
            _avatarText.Text = "小";
            _sublineText.Text = "预览 · 按住卡片拖动";
            _sublineText.Foreground = NormalSubline;
            _progressHost.Visibility = Visibility.Collapsed;
        }

        private void RenderNormal(NotificationItem item)
        {
            _senderText.Text = item.Sender;
            _messageText.Text = item.Message;
            var elements = TextProcessing.SplitTextElements(TextProcessing.Normalize(item.Sender));
            _avatarText.Text = elements.Count > 0 ? ShortenAvatar(elements[0]) : "Q";
            _sublineText.Text = item.IsTest ? "测试提醒 · 不会打扰 QQ" : "QQ 新消息 · 可拖动";
            _sublineText.Foreground = item.IsTest ? TestSubline : NormalSubline;
            _progressHost.Visibility = Visibility.Visible;
        }

        private static string ShortenAvatar(string element)
        {
            if (string.IsNullOrEmpty(element)) return "Q";
            // Keep the avatar to one grapheme even if the sender starts with a complex ZWJ emoji.
            var info = new System.Globalization.StringInfo(element);
            if (info.LengthInTextElements > 0)
            {
                try { return info.SubstringByTextElements(0, 1); } catch { }
            }
            return element.Length > 2 ? element.Substring(0, 2) : element;
        }

        private void ShowNext()
        {
            _transition++;
            _tickTimer.Stop();
            if (_closed) return;
            if (_previewMode) { _showing = false; return; }
            if (_queue.Count == 0)
            {
                _current = null;
                if (_showing || _window.IsVisible) FadeOutAndHide();
                _showing = false;
                return;
            }

            _current = _queue.Dequeue();
            _showing = true;
            _dragging = false;
            RenderNormal(_current);
            ShowWindowAtSavedPosition();
            _shownAt = DateTime.UtcNow;
            _duration = TimeSpan.FromSeconds(Math.Max(1, _controller.Config.DurationSeconds));
            _progressScale.ScaleX = 1;
            FadeIn();
            _tickTimer.Start();
        }

        private void ShowWindowAtSavedPosition()
        {
            if (_closed) return;
            UpdateDpiScale();
            int w, h;
            GetPixelSize(out w, out h);
            if (!_window.IsVisible)
            {
                _window.Opacity = 0;
                _window.Show();
            }
            List<MonitorInfo> monitors = _controller.RefreshMonitors();
            MonitorInfo monitor;
            System.Drawing.Point pos = PositionHelper.ResolvePosition(_controller.Config, monitors, w, h, out monitor);
            if (_handle == IntPtr.Zero) _handle = new WindowInteropHelper(_window).Handle;
            NativeMethods.SetWindowPos(_handle, NativeMethods.HWND_TOPMOST, pos.X, pos.Y, w, h,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            _window.Topmost = true;
        }

        private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_closed || e.LeftButton != MouseButtonState.Pressed || e.ClickCount != 1) return;
            e.Handled = true;
            _dragging = true;
            _tickTimer.Stop();
            try
            {
                if (_handle == IntPtr.Zero) _handle = new WindowInteropHelper(_window).Handle;
                NativeMethods.ReleaseCapture();
                // Use the native window move loop. SendMessage returns when the user
                // releases the mouse button (or cancels the drag with Esc).
                NativeMethods.SendMessage(_handle, NativeMethods.WM_NCLBUTTONDOWN,
                    new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Log.Error("Overlay drag failed", ex);
            }
            finally
            {
                _dragging = false;
            }
            ApplyDraggedPosition();
            if (_showing && _current != null && !_previewMode)
            {
                _shownAt = DateTime.UtcNow;
                if (!_tickTimer.IsEnabled) _tickTimer.Start();
            }
        }

        private void ApplyDraggedPosition()
        {
            if (_closed || _handle == IntPtr.Zero) return;
            NativeMethods.RECT rect;
            if (!NativeMethods.GetWindowRect(_handle, out rect)) return;
            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;
            var monitors = _controller.RefreshMonitors();
            var center = new System.Drawing.Point(rect.Left + w / 2, rect.Top + h / 2);
            MonitorInfo monitor = DisplayService.ForPoint(monitors, center);
            if (monitor == null) return;
            System.Drawing.Point pos = PositionHelper.ConstrainToWorkArea(rect.Left, rect.Top, w, h, monitor.WorkArea);
            if (_controller.Config.SnapToEdges)
            {
                pos = PositionHelper.SnapToEdges(pos.X, pos.Y, w, h, monitor.WorkArea,
                    (int)Math.Round(PositionHelper.SnapDistance * _dpiScale));
            }
            NativeMethods.SetWindowPos(_handle, IntPtr.Zero, pos.X, pos.Y, w, h,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOSIZE);
            _controller.OnOverlayMoved(pos.X, pos.Y, monitor.DeviceName);
        }

        private void FadeIn()
        {
            double from = _window.Opacity;
            if (from < 0.01) from = 0;
            var fade = new DoubleAnimation(from, 1.0, TimeSpan.FromMilliseconds(150));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _window.BeginAnimation(Window.OpacityProperty, fade);
            if (!_window.IsVisible) _slideTransform.Y = -4;
            var slide = new DoubleAnimation(_slideTransform.Y, 0.0, TimeSpan.FromMilliseconds(160));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void TickTimer_Tick(object sender, EventArgs e)
        {
            if (_closed || _previewMode || _dragging || !_showing || _current == null) return;
            var elapsed = DateTime.UtcNow - _shownAt;
            double remaining = 1.0 - elapsed.TotalMilliseconds / Math.Max(1.0, _duration.TotalMilliseconds);
            if (remaining <= 0)
            {
                _progressScale.ScaleX = 0;
                FadeOutThenAdvance();
                return;
            }
            if (remaining > 1.0) remaining = 1.0;
            _progressScale.ScaleX = remaining;
        }

        private void FadeOutThenAdvance()
        {
            _tickTimer.Stop();
            int id = ++_transition;
            if (!_window.IsVisible)
            {
                _current = null;
                _showing = false;
                ShowNext();
                return;
            }
            var fade = new DoubleAnimation(_window.Opacity, 0.0, TimeSpan.FromMilliseconds(150));
            fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            fade.Completed += delegate
            {
                if (id != _transition) return;
                ResetOverlayWindow();
                _current = null;
                _showing = false;
                if (!_previewMode && _queue.Count > 0) ShowNext();
            };
            _window.BeginAnimation(Window.OpacityProperty, fade);
        }

        private void FadeOutAndHide()
        {
            _tickTimer.Stop();
            int id = ++_transition;
            if (!_window.IsVisible)
            {
                ResetOverlayWindow();
                return;
            }
            var fade = new DoubleAnimation(_window.Opacity, 0.0, TimeSpan.FromMilliseconds(140));
            fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            fade.Completed += delegate
            {
                if (id != _transition) return;
                ResetOverlayWindow();
            };
            _window.BeginAnimation(Window.OpacityProperty, fade);
        }

        private void ResetOverlayWindow()
        {
            _window.BeginAnimation(Window.OpacityProperty, null);
            _window.Opacity = 0;
            _slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            _slideTransform.Y = 0;
            if (_window.IsVisible) _window.Hide();
        }

        /// <summary>Renders the live window visual to a transparent PNG (for previews/QA).</summary>
        public void SaveSnapshot(string path)
        {
            if (_handle == IntPtr.Zero) _handle = new WindowInteropHelper(_window).Handle;
            int w, h;
            GetPixelSize(out w, out h);
            if (!_window.IsVisible)
            {
                _window.Opacity = 1;
                _window.Show();
                NativeMethods.SetWindowPos(_handle, NativeMethods.HWND_TOPMOST, 30, 30, w, h,
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }
            _controller.ExportVisualPng(_window, path, w, h);
        }
    }
}
