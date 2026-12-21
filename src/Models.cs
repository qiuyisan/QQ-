using System;
using System.Drawing;
using System.Runtime.Serialization;

namespace QQLightNotify
{
    [DataContract]
    public class AppConfig
    {
        [DataMember(Order = 1)] public int Version { get; set; }
        [DataMember(Order = 2)] public string MonitorDevice { get; set; }
        [DataMember(Order = 3)] public string Preset { get; set; }
        [DataMember(Order = 4)] public int X { get; set; }
        [DataMember(Order = 5)] public int Y { get; set; }
        [DataMember(Order = 6)] public int DurationSeconds { get; set; }
        [DataMember(Order = 7)] public bool AutoStart { get; set; }
        [DataMember(Order = 8)] public bool Paused { get; set; }
        [DataMember(Order = 9)] public bool HasRequestedAccess { get; set; }
        [DataMember(Order = 10)] public bool SnapToEdges { get; set; }

        public static AppConfig CreateDefault()
        {
            var c = new AppConfig();
            c.Version = 1;
            c.MonitorDevice = "";
            c.Preset = "TopRight";
            c.X = int.MinValue;
            c.Y = int.MinValue;
            c.DurationSeconds = 6;
            c.AutoStart = false;
            c.Paused = false;
            c.HasRequestedAccess = false;
            c.SnapToEdges = true;
            return c;
        }

        public void Normalize()
        {
            if (Version <= 0) Version = 1;
            if (MonitorDevice == null) MonitorDevice = "";
            if (string.IsNullOrWhiteSpace(Preset)) Preset = "TopRight";
            if (Preset != "TopLeft" && Preset != "TopRight" && Preset != "BottomLeft" &&
                Preset != "BottomRight" && Preset != "Center" && Preset != "Custom")
            {
                Preset = "TopRight";
            }
            if (DurationSeconds < 3) DurationSeconds = 3;
            if (DurationSeconds > 15) DurationSeconds = 15;
        }
    }

    public class NotificationItem
    {
        public string Key { get; set; }
        public string Id { get; set; }
        public string Sender { get; set; }
        public string Message { get; set; }
        public string FullMessage { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public bool IsTest { get; set; }
    }

    public class ParsedNotification
    {
        public string Sender { get; set; }
        public string Message { get; set; }
        public string FullMessage { get; set; }
    }

    public class MonitorInfo
    {
        public string DeviceName { get; set; }
        public Rectangle Bounds { get; set; }
        public Rectangle WorkArea { get; set; }
        public bool IsPrimary { get; set; }
        public int Index { get; set; }

        public override string ToString()
        {
            return string.Format("显示器 {0}{1}", Index + 1, IsPrimary ? "（主屏）" : "");
        }
    }

    public enum OverallState
    {
        Starting,
        Listening,
        Paused,
        NeedsAccess,
        WaitingForAccess,
        SystemNotificationsDisabled,
        QQNotificationsDisabled,
        QQNotRunning,
        ChannelError
    }

    public class StatusSnapshot
    {
        public OverallState State { get; set; }
        public string ChipText { get; set; }
        public string Description { get; set; }
        public string AccessText { get; set; }
        public string ToastText { get; set; }
        public string QQText { get; set; }
        public string ErrorDetail { get; set; }
        public bool AccessAllowed { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
