using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using QQLightNotify;

namespace QQLightNotifyTests
{
    internal static class TestHarness
    {
        private static int _passed;
        private static int _failed;
        private static readonly List<string> Failures = new List<string>();

        private static void Check(string name, bool condition, string detail)
        {
            if (condition) { _passed++; return; }
            _failed++;
            string line = "FAIL: " + name + (string.IsNullOrEmpty(detail) ? "" : " | " + detail);
            Failures.Add(line);
            Console.WriteLine("FAIL " + name);
        }

        private static void Eq(string name, string expected, string actual)
        {
            Check(name, string.Equals(expected, actual, StringComparison.Ordinal),
                "expected=[" + expected + "] actual=[" + actual + "]");
        }

        private static void EqInt(string name, int expected, int actual)
        {
            Check(name, expected == actual, "expected=" + expected + " actual=" + actual);
        }

        private static string Repeat(string value, int count)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++) sb.Append(value);
            return sb.ToString();
        }

        private static List<string> Texts(params string[] values)
        {
            return new List<string>(values);
        }

        private static int Main()
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            string dataDir = Environment.GetEnvironmentVariable("QQLIGHTNOTIFY_DATA_DIR");
            if (string.IsNullOrEmpty(dataDir))
            {
                dataDir = Path.Combine(Path.GetTempPath(), "QQLightNotifyTests");
                Environment.SetEnvironmentVariable("QQLIGHTNOTIFY_DATA_DIR", dataDir);
            }
            try
            {
                TestText();
                TestParser();
                TestMatcher();
                TestTracker();
                TestPositions();
                TestConfig(dataDir);
            }
            catch (Exception ex)
            {
                _failed++;
                Failures.Add("EXCEPTION: " + ex);
                Console.WriteLine("FAIL exception " + ex.GetType().Name);
            }

            Console.WriteLine("Passed: " + _passed + "; Failed: " + _failed);
            try
            {
                string reportPath = Path.Combine(Path.GetDirectoryName(typeof(TestHarness).Assembly.Location), "test-report.txt");
                var report = new StringBuilder();
                report.AppendLine("Passed: " + _passed + "; Failed: " + _failed);
                foreach (string f in Failures) report.AppendLine(f);
                File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
            }
            catch { }
            return _failed == 0 ? 0 : 1;
        }

        private static void TestText()
        {
            Eq("Normalize", "你好 世界 !", TextProcessing.Normalize("  你好\r\n\t世界  !  "));
            Eq("Normalize bidi and zero width", "你好 世界", TextProcessing.Normalize("\uFEFF你好\u200B \u202E世界\u200F"));
            Eq("Preview short", "你好", TextProcessing.BuildPreview("你好", 10));
            Eq("Preview exactly ten", "一二三四五六七八九十", TextProcessing.BuildPreview("一二三四五六七八九十", 10));
            Eq("Preview eleven", "一二三四五六七八九十...", TextProcessing.BuildPreview("一二三四五六七八九十一", 10));
            Eq("Preview sample", "今晚七点老地方见，不...", TextProcessing.BuildPreview("今晚七点老地方见，不要迟到啦！", 10));
            Eq("Preview English", "HelloWorld...", TextProcessing.BuildPreview("HelloWorld!", 10));
            Eq("Preview empty", "发来一条新消息", TextProcessing.BuildPreview(" \r\n ", 10));
            Eq("Preview columns", "第一行 第二行", TextProcessing.BuildPreview("第一行\n第二行\t", 10));
            string face = char.ConvertFromUtf32(0x1F600);
            Eq("Preview emoji count", Repeat(face, 10) + "...", TextProcessing.BuildPreview(Repeat(face, 11), 10));
            EqInt("Emoji grapheme count", 11, TextProcessing.SplitTextElements(Repeat(face, 11)).Count);
            string family = "👨‍👩‍👧‍👦";
            EqInt("ZWJ family grapheme count", 11, TextProcessing.SplitTextElements(Repeat(family, 11)).Count);
            Eq("Preview ZWJ family", Repeat(family, 10) + "...", TextProcessing.BuildPreview(Repeat(family, 11), 10));
            string flag = "🇨🇳";
            EqInt("Flag grapheme count", 11, TextProcessing.SplitTextElements(Repeat(flag, 11)).Count);
            Eq("Preview flags", Repeat(flag, 10) + "...", TextProcessing.BuildPreview(Repeat(flag, 11), 10));
            string combined = "e\u0301";
            EqInt("Combining sequence count", 11, TextProcessing.SplitTextElements(Repeat(combined, 11)).Count);
            Eq("Preview combining", Repeat(combined, 10) + "...", TextProcessing.BuildPreview(Repeat(combined, 11), 10));
            Check("Fingerprint stable", TextProcessing.Fingerprint("张三|你好") == TextProcessing.Fingerprint("张三|你好"), "");
            Check("Fingerprint differs", TextProcessing.Fingerprint("张三|你好") != TextProcessing.Fingerprint("张三|你好!"), "");
        }

        private static void TestParser()
        {
            ParsedNotification p = NotificationParser.Parse(Texts("张三", "这是一条超过十个字的测试消息"));
            Eq("Parser sender", "张三", p.Sender);
            Eq("Parser long preview", "这是一条超过十个字的...", p.Message);
            Eq("Parser long full", "这是一条超过十个字的测试消息", p.FullMessage);

            p = NotificationParser.Parse(Texts("张三", "张三：你好"));
            Eq("Parser strip prefix fullwidth", "你好", p.Message);
            p = NotificationParser.Parse(Texts("李四", "李四: 明天见"));
            Eq("Parser strip prefix ascii", "明天见", p.Message);
            p = NotificationParser.Parse(Texts("王五", "王五", "第二行内容"));
            Eq("Parser repeated sender line", "第二行内容", p.Message);
            p = NotificationParser.Parse(Texts("张三", ""));
            Eq("Parser empty body sender", "张三", p.Sender);
            Eq("Parser empty body fallback", "发来一条新消息", p.Message);
            p = NotificationParser.Parse(Texts("张三"));
            Eq("Parser single element sender", "QQ", p.Sender);
            Eq("Parser single element body", "张三", p.Message);
            p = NotificationParser.Parse(new List<string>());
            Eq("Parser no text sender", "QQ", p.Sender);
            Eq("Parser no text body", "发来一条新消息", p.Message);
            p = NotificationParser.Parse(Texts("", "你好", "世界"));
            Eq("Parser blank title sender", "你好", p.Sender);
            Eq("Parser blank title body", "世界", p.Message);
            p = NotificationParser.Parse(Texts("这是一个很长很长的发送者名称超过二十四个字符需要截断显示", "你好"));
            Check("Parser long sender truncated", p.Sender.EndsWith("...") && p.Sender.Length <= 27, p.Sender);
            Check("Diagnostic skipped", NotificationParser.IsKnownDiagnostic(Texts("Fuyu QQ notification diagnostic", "Local channel test; this is not a chat message.")), "");
            Check("Real message not diagnostic", !NotificationParser.IsKnownDiagnostic(Texts("张三", "你好")), "");
        }

        private static void TestMatcher()
        {
            Check("Matcher AUMID QQ", QQAppMatcher.Matches("QQ", "QQ"), "");
            Check("Matcher display only", QQAppMatcher.Matches("", "QQ"), "");
            Check("Matcher com.tencent.qq", QQAppMatcher.Matches("com.tencent.qq", "QQ"), "");
            Check("Matcher QQ.NT", QQAppMatcher.Matches("QQ.NT", "QQ"), "");
            Check("Matcher not QQ music", !QQAppMatcher.Matches("QQMusic", "QQ音乐"), "");
            Check("Matcher not QQ browser", !QQAppMatcher.Matches("QQBrowser", "QQ浏览器"), "");
            Check("Matcher not WeChat", !QQAppMatcher.Matches("WeChat", "微信"), "");
            Check("Matcher display Tencent QQ", QQAppMatcher.Matches("", "腾讯QQ"), "");
        }

        private static CapturedNotification Cap(string id, DateTimeOffset at, params string[] texts)
        {
            return new CapturedNotification { Id = id, CreatedAt = at, Texts = new List<string>(texts) };
        }

        private static void TestTracker()
        {
            var t = new NotificationTracker();
            var t0 = new DateTimeOffset(2026, 12, 21, 19, 0, 0, TimeSpan.FromHours(8));
            List<NotificationItem> items = t.Process(new List<CapturedNotification> { Cap("1", t0, "旧消息", "历史内容") });
            Check("Tracker baseline consumes existing", items.Count == 0 && t.BaselineDone, "");
            items = t.Process(new List<CapturedNotification> { Cap("1", t0, "旧消息", "历史内容") });
            Check("Tracker does not replay baseline", items.Count == 0, "");

            items = t.Process(new List<CapturedNotification>
            {
                Cap("1", t0, "旧消息", "历史内容"),
                Cap("2", t0.AddSeconds(1), "张三", "这是一条超过十个字的测试消息")
            });
            Check("Tracker emits only new item", items.Count == 1 && items[0].Id == "2" && items[0].Sender == "张三", "");
            Check("Tracker new item preview", items.Count == 1 && items[0].Message == "这是一条超过十个字的...", "");

            items = t.Process(new List<CapturedNotification> { Cap("2", t0.AddSeconds(1), "张三", "这是一条超过十个字的测试消息") });
            Check("Tracker deduplicates unchanged", items.Count == 0, "");

            items = t.Process(new List<CapturedNotification> { Cap("2", t0.AddSeconds(1), "张三", "同一条通知更新了内容并且超过十个字") });
            Check("Tracker treats an in-place update as new", items.Count == 1 && items[0].Message == "同一条通知更新了内容...", items.Count > 0 ? items[0].Message : "none");

            items = t.Process(new List<CapturedNotification>
            {
                Cap("4", t0.AddSeconds(5), "李四", "后到的消息"),
                Cap("3", t0.AddSeconds(4), "王五", "先到的消息"),
                Cap("5", t0.AddSeconds(6), "Fuyu QQ notification diagnostic", "Local channel test; this is not a chat message.")
            });
            Check("Tracker sorts by creation time", items.Count == 2 && items[0].Id == "3" && items[1].Id == "4", "count=" + items.Count);
            Check("Tracker ignores known diagnostics", items.All(x => x.Sender != "Fuyu QQ notification diagnostic"), "");
        }

        private static MonitorInfo PrimaryMonitor()
        {
            var m = new MonitorInfo();
            m.DeviceName = @"\\.\DISPLAY1";
            m.Bounds = new Rectangle(0, 0, 1920, 1080);
            m.WorkArea = new Rectangle(0, 0, 1920, 1040);
            m.IsPrimary = true;
            m.Index = 0;
            return m;
        }

        private static void TestPositions()
        {
            MonitorInfo m = PrimaryMonitor();
            Point p = PositionHelper.ComputePreset(m, "TopRight", 420, 152, 24);
            Check("TopRight position", p.X == 1476 && p.Y == 24, p.ToString());
            p = PositionHelper.ComputePreset(m, "TopLeft", 420, 152, 24);
            Check("TopLeft position", p.X == 24 && p.Y == 24, p.ToString());
            p = PositionHelper.ComputePreset(m, "BottomLeft", 420, 152, 24);
            Check("BottomLeft position", p.X == 24 && p.Y == 864, p.ToString());
            p = PositionHelper.ComputePreset(m, "BottomRight", 420, 152, 24);
            Check("BottomRight position", p.X == 1476 && p.Y == 864, p.ToString());
            p = PositionHelper.ComputePreset(m, "Center", 420, 152, 24);
            Check("Center position", p.X == 750 && p.Y == 444, p.ToString());
            p = PositionHelper.ComputePreset(m, "TopRight", 420, 152, 24);
            Check("Preset is clamped", p.X <= 1476 && p.Y >= 24, p.ToString());

            p = PositionHelper.ConstrainToWorkArea(-300, -100, 420, 152, m.WorkArea);
            Check("Constrain negative", p.X == 0 && p.Y == 0, p.ToString());
            p = PositionHelper.ConstrainToWorkArea(5000, 5000, 420, 152, m.WorkArea);
            Check("Constrain large", p.X == 1500 && p.Y == 888, p.ToString());
            p = PositionHelper.SnapToEdges(10, 880, 420, 152, m.WorkArea, 24);
            Check("Snap edges", p.X == 0 && p.Y == 888, p.ToString());
            p = PositionHelper.SnapToEdges(40, 40, 420, 152, m.WorkArea, 24);
            Check("Snap leaves middle", p.X == 40 && p.Y == 40, p.ToString());

            var monitors = new List<MonitorInfo>();
            monitors.Add(m);
            AppConfig cfg = AppConfig.CreateDefault();
            MonitorInfo resolved;
            p = PositionHelper.ResolvePosition(cfg, monitors, 420, 152, out resolved);
            Check("Resolve default TopRight", p.X == 1476 && p.Y == 24 && resolved.DeviceName == m.DeviceName, p.ToString());
            cfg.Preset = "BottomLeft"; cfg.X = int.MinValue; cfg.Y = int.MinValue; cfg.MonitorDevice = m.DeviceName;
            p = PositionHelper.ResolvePosition(cfg, monitors, 420, 152, out resolved);
            Check("Resolve BottomLeft", p.X == 24 && p.Y == 864, p.ToString());
            cfg.Preset = "Custom"; cfg.X = 99999; cfg.Y = -50;
            p = PositionHelper.ResolvePosition(cfg, monitors, 420, 152, out resolved);
            Check("Resolve custom clamped", p.X == 1500 && p.Y == 0, p.ToString());

            var second = new MonitorInfo { DeviceName = @"\\.\DISPLAY2", Bounds = new Rectangle(-1280, 0, 1280, 1024), WorkArea = new Rectangle(-1280, 0, 1280, 984), IsPrimary = false, Index = 1 };
            p = PositionHelper.ComputePreset(second, "TopRight", 420, 152, 24);
            Check("Negative-origin monitor", p.X == -444 && p.Y == 24, p.ToString());
        }

        private static void TestConfig(string dataDir)
        {
            Directory.CreateDirectory(dataDir);
            string path = Path.Combine(dataDir, "config.json");
            if (File.Exists(path)) File.Delete(path);
            AppConfig cfg = AppConfig.CreateDefault();
            cfg.X = 123; cfg.Y = 456; cfg.Preset = "Custom"; cfg.MonitorDevice = @"\\.\DISPLAY2";
            cfg.DurationSeconds = 9; cfg.AutoStart = true; cfg.Paused = true; cfg.HasRequestedAccess = true; cfg.SnapToEdges = false;
            ConfigStore.Save(cfg);
            AppConfig loaded = ConfigStore.Load();
            Check("Config round trip", loaded.X == 123 && loaded.Y == 456 && loaded.DurationSeconds == 9 &&
                loaded.Preset == "Custom" && loaded.MonitorDevice == @"\\.\DISPLAY2" && loaded.AutoStart &&
                loaded.Paused && loaded.HasRequestedAccess && !loaded.SnapToEdges, "loaded=" + path);
            File.WriteAllText(path, "{broken json", new UTF8Encoding(false));
            AppConfig fallback = ConfigStore.Load();
            Check("Config corrupt fallback", fallback.DurationSeconds == 6 && fallback.Preset == "TopRight", "");
            cfg = AppConfig.CreateDefault();
            cfg.DurationSeconds = 99; cfg.Normalize();
            Check("Config duration clamp", cfg.DurationSeconds == 15, "");
        }
    }
}
