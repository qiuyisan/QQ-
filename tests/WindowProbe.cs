using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace QQLightNotifyTests
{
    /// <summary>Small test helper: lists visible top-level windows for a PID.</summary>
    internal static class WindowProbe
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        private static int Main(string[] args)
        {
            if (args.Length < 1) return 2;
            uint want;
            if (!uint.TryParse(args[0], out want)) return 2;
            Console.OutputEncoding = new UTF8Encoding(false);
            bool allClasses = args.Length > 1 && args[1] == "--all";
            var lines = new List<string>();
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (pid != want || !IsWindowVisible(hWnd)) return true;
                var cls = new StringBuilder(256);
                GetClassName(hWnd, cls, cls.Capacity);
                if (!allClasses && !cls.ToString().StartsWith("HwndWrapper", StringComparison.Ordinal)) return true;
                var title = new StringBuilder(512);
                GetWindowText(hWnd, title, title.Capacity);
                RECT r;
                GetWindowRect(hWnd, out r);
                string titleB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(title.ToString()));
                lines.Add(hWnd.ToInt64() + "|" + r.Left + "|" + r.Top + "|" + r.Right + "|" + r.Bottom + "|" + titleB64 + "|" + cls);
                return true;
            }, IntPtr.Zero);
            foreach (string line in lines) Console.WriteLine(line);
            return 0;
        }
    }
}
