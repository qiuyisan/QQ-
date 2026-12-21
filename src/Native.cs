using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QQLightNotify
{
    public static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        public const long WS_EX_NOACTIVATE = 0x08000000L;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 2;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint WM_COPYDATA = 0x004A;
        public const uint SMTO_ABORTIFHUNG = 0x0002;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const uint MONITORINFOF_PRIMARY = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT lprcMonitor, IntPtr dwData);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct COPYDATASTRUCT
        {
            public IntPtr dwData;
            public int cbData;
            public IntPtr lpData;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
            ref COPYDATASTRUCT lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);
    }

    public static class DisplayService
    {
        public static List<MonitorInfo> GetMonitors()
        {
            var raw = new List<MonitorInfo>();
            NativeMethods.MonitorEnumProc callback = delegate(IntPtr hMonitor, IntPtr hdc, ref NativeMethods.RECT rect, IntPtr data)
            {
                var mi = new NativeMethods.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX));
                if (NativeMethods.GetMonitorInfo(hMonitor, ref mi))
                {
                    var info = new MonitorInfo();
                    info.DeviceName = mi.szDevice ?? "";
                    info.Bounds = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
                    info.WorkArea = Rectangle.FromLTRB(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
                    info.IsPrimary = (mi.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0;
                    raw.Add(info);
                }
                return true;
            };
            try { NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero); }
            catch (Exception ex) { Log.Error("Monitor enumeration failed", ex); }
            GC.KeepAlive(callback);
            if (raw.Count == 0)
            {
                // A safe fallback if the desktop is in an unusual state.
                var info = new MonitorInfo();
                info.DeviceName = @"\\.\DISPLAY1";
                info.Bounds = new Rectangle(0, 0, 1366, 768);
                info.WorkArea = new Rectangle(0, 0, 1366, 728);
                info.IsPrimary = true;
                raw.Add(info);
            }
            var sorted = raw.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.Bounds.X).ThenBy(m => m.Bounds.Y).ToList();
            for (int i = 0; i < sorted.Count; i++) sorted[i].Index = i;
            return sorted;
        }

        public static MonitorInfo Primary(List<MonitorInfo> monitors)
        {
            if (monitors == null || monitors.Count == 0) return null;
            return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        }

        public static MonitorInfo ForDevice(List<MonitorInfo> monitors, string deviceName)
        {
            if (monitors == null || monitors.Count == 0) return null;
            if (!string.IsNullOrEmpty(deviceName))
            {
                var found = monitors.FirstOrDefault(m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }
            return Primary(monitors);
        }

        public static MonitorInfo ForPoint(List<MonitorInfo> monitors, Point point)
        {
            if (monitors == null || monitors.Count == 0) return null;
            foreach (var m in monitors) if (m.Bounds.Contains(point)) return m;
            // Nearest monitor by squared distance to its rectangle.
            MonitorInfo best = null;
            long bestDist = long.MaxValue;
            foreach (var m in monitors)
            {
                int dx = point.X < m.Bounds.Left ? m.Bounds.Left - point.X : (point.X >= m.Bounds.Right ? point.X - (m.Bounds.Right - 1) : 0);
                int dy = point.Y < m.Bounds.Top ? m.Bounds.Top - point.Y : (point.Y >= m.Bounds.Bottom ? point.Y - (m.Bounds.Bottom - 1) : 0);
                long d = (long)dx * dx + (long)dy * dy;
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best ?? Primary(monitors);
        }
    }

    public static class PositionHelper
    {
        public const int DefaultMargin = 24;
        public const int SnapDistance = 24;

        public static Point ComputePreset(MonitorInfo monitor, string preset, int width, int height, int margin)
        {
            Rectangle work = monitor.WorkArea;
            int x, y;
            switch (preset)
            {
                case "TopLeft":
                    x = work.Left + margin; y = work.Top + margin; break;
                case "BottomLeft":
                    x = work.Left + margin; y = work.Bottom - height - margin; break;
                case "BottomRight":
                    x = work.Right - width - margin; y = work.Bottom - height - margin; break;
                case "Center":
                    x = work.Left + (work.Width - width) / 2; y = work.Top + (work.Height - height) / 2; break;
                case "TopRight":
                default:
                    x = work.Right - width - margin; y = work.Top + margin; break;
            }
            return ClampWithMargin(x, y, width, height, work, margin);
        }

        public static Point ClampWithMargin(int x, int y, int width, int height, Rectangle work, int margin)
        {
            int minX = work.Left + margin;
            int maxX = work.Right - width - margin;
            int minY = work.Top + margin;
            int maxY = work.Bottom - height - margin;
            int cx = minX <= maxX ? Clamp(x, minX, maxX) : work.Left + (work.Width - width) / 2;
            int cy = minY <= maxY ? Clamp(y, minY, maxY) : work.Top + (work.Height - height) / 2;
            return new Point(cx, cy);
        }

        /// <summary>Keeps the whole window inside the work area after a drag.</summary>
        public static Point ConstrainToWorkArea(int x, int y, int width, int height, Rectangle work)
        {
            return new Point(Clamp(x, work.Left, Math.Max(work.Left, work.Right - width)),
                             Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height)));
        }

        public static Point SnapToEdges(int x, int y, int width, int height, Rectangle work, int threshold)
        {
            if (Math.Abs(x - work.Left) <= threshold) x = work.Left;
            if (Math.Abs((work.Right - width) - x) <= threshold) x = work.Right - width;
            if (Math.Abs(y - work.Top) <= threshold) y = work.Top;
            if (Math.Abs((work.Bottom - height) - y) <= threshold) y = work.Bottom - height;
            return new Point(x, y);
        }

        public static Point ResolvePosition(AppConfig config, List<MonitorInfo> monitors, int width, int height, out MonitorInfo monitor)
        {
            monitor = DisplayService.ForDevice(monitors, config.MonitorDevice);
            if (monitor == null) return new Point(24, 24);
            if (config.Preset == "Custom" && config.X != int.MinValue && config.Y != int.MinValue)
            {
                return ClampWithMargin(config.X, config.Y, width, height, monitor.WorkArea, 0);
            }
            string preset = string.IsNullOrEmpty(config.Preset) || config.Preset == "Custom" ? "TopRight" : config.Preset;
            return ComputePreset(monitor, preset, width, height, DefaultMargin);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public static class EnvironmentProbe
    {
        public static bool IsSystemToastEnabled()
        {
            try
            {
                object v = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\PushNotifications",
                    "ToastEnabled", 1);
                if (v == null) return true;
                return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) != 0;
            }
            catch { return true; }
        }

        public static bool IsQQToastEnabled()
        {
            try
            {
                object v = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\QQ",
                    "Enabled", 1);
                if (v == null) return true;
                return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) != 0;
            }
            catch { return true; }
        }

        public static bool IsQQRunning()
        {
            try
            {
                Process[] ps = Process.GetProcessesByName("QQ");
                bool any = ps.Length > 0;
                for (int i = 0; i < ps.Length; i++) ps[i].Dispose();
                return any;
            }
            catch { return false; }
        }

        public static void OpenWindowsNotificationSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error("Could not open Windows notification settings", ex);
            }
        }
    }
}
