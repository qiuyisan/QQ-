using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace QQLightNotify
{
    /// <summary>Text cleanup, grapheme-aware truncation and toast text parsing.</summary>
    public static class TextProcessing
    {
        public const int PreviewLimit = 10;

        public static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var sb = new StringBuilder(input.Length);
            bool pendingSpace = false;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                // Remove invisible formatting/bidi characters. ZWJ is kept for emoji sequences.
                if (c == '\uFEFF' || c == '\u200B' || c == '\u200E' || c == '\u200F' ||
                    c == '\u061C' || (c >= '\u202A' && c <= '\u202E') ||
                    (c >= '\u2066' && c <= '\u2069'))
                {
                    continue;
                }
                if (c == '\u200D')
                {
                    if (sb.Length > 0 && !pendingSpace) sb.Append(c);
                    continue;
                }
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = true;
                    continue;
                }
                if (char.IsControl(c)) continue;
                if (pendingSpace && sb.Length > 0) sb.Append(' ');
                pendingSpace = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool IsRegionalIndicatorCodePoint(int cp)
        {
            return cp >= 0x1F1E6 && cp <= 0x1F1FF;
        }

        private static bool IsExtendCodePoint(int cp)
        {
            return (cp >= 0x1F3FB && cp <= 0x1F3FF) || cp == 0xFE0F || cp == 0x20E3 ||
                   (cp >= 0xE0020 && cp <= 0xE007F);
        }

        private static int FirstCodePoint(string s)
        {
            if (string.IsNullOrEmpty(s)) return -1;
            if (s.Length >= 2 && char.IsSurrogatePair(s, 0)) return char.ConvertToUtf32(s, 0);
            return s[0];
        }

        private static bool IsSingleRegionalIndicator(string s)
        {
            return !string.IsNullOrEmpty(s) && s.Length == 2 && char.IsSurrogatePair(s, 0) &&
                   IsRegionalIndicatorCodePoint(char.ConvertToUtf32(s, 0));
        }

        /// <summary>
        /// Splits text into user-perceived characters. .NET Framework's StringInfo
        /// does not join ZWJ emoji sequences, flags or skin-tone modifiers, so a
        /// small amount of additional joining is done here.
        /// </summary>
        public static List<string> SplitTextElements(string normalized)
        {
            var raw = new List<string>();
            if (string.IsNullOrEmpty(normalized)) return raw;
            var e = StringInfo.GetTextElementEnumerator(normalized);
            while (e.MoveNext()) raw.Add((string)e.Current);

            var merged = new List<string>();
            for (int i = 0; i < raw.Count; i++)
            {
                string cur = raw[i];
                while (i + 1 < raw.Count)
                {
                    string next = raw[i + 1];
                    bool join = false;
                    if (cur.EndsWith("\u200D", StringComparison.Ordinal)) join = true;
                    else if (next.StartsWith("\u200D", StringComparison.Ordinal)) join = true;
                    else if (IsSingleRegionalIndicator(cur) && IsRegionalIndicatorCodePoint(FirstCodePoint(next))) join = true;
                    else if (IsExtendCodePoint(FirstCodePoint(next))) join = true;
                    if (!join) break;
                    i++;
                    cur += next;
                }
                merged.Add(cur);
            }
            return merged;
        }

        public static string BuildPreview(string rawMessage, int limit)
        {
            string normalized = Normalize(rawMessage);
            if (normalized.Length == 0) return "发来一条新消息";
            var elements = SplitTextElements(normalized);
            if (elements.Count <= limit) return normalized;
            var sb = new StringBuilder();
            for (int i = 0; i < limit; i++) sb.Append(elements[i]);
            sb.Append("...");
            return sb.ToString();
        }

        public static string LimitSender(string rawSender, int limit)
        {
            string normalized = Normalize(rawSender);
            if (normalized.Length == 0) return "QQ";
            var elements = SplitTextElements(normalized);
            if (elements.Count <= limit) return normalized;
            var sb = new StringBuilder();
            for (int i = 0; i < limit; i++) sb.Append(elements[i]);
            sb.Append("...");
            return sb.ToString();
        }

        public static string Fingerprint(string value)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
                for (int i = 0; i < bytes.Length; i++)
                {
                    h ^= bytes[i];
                    h *= 1099511628211UL;
                }
                return h.ToString("X16", CultureInfo.InvariantCulture);
            }
        }
    }

    public static class QQAppMatcher
    {
        /// <summary>Conservative matching: avoid showing notifications from QQ Music / Games / Browser.</summary>
        public static bool Matches(string appUserModelId, string displayName)
        {
            if (!string.IsNullOrWhiteSpace(appUserModelId))
            {
                string a = appUserModelId.Trim().ToLowerInvariant();
                if (a == "qq" || a == "qqnt" || a == "qq.exe" || a == "tencent.qq" ||
                    a == "com.tencent.qq" || a == "com.tencent.qqnt" || a == "com.tencent.mobileqq")
                {
                    return true;
                }
                if (a.StartsWith("qq.", StringComparison.Ordinal) ||
                    a.StartsWith("qq_", StringComparison.Ordinal) ||
                    a.StartsWith("qq-", StringComparison.Ordinal))
                {
                    return true;
                }
            }
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                string d = displayName.Trim().ToLowerInvariant();
                if (d == "qq" || d == "qqnt" || d == "腾讯qq" || d == "腾讯 qq") return true;
            }
            return false;
        }
    }

    public static class NotificationParser
    {
        public static bool IsKnownDiagnostic(IList<string> texts)
        {
            if (texts == null || texts.Count == 0) return false;
            string first = (texts[0] ?? "").Trim();
            if (first != "Fuyu QQ notification diagnostic" &&
                first != "FocuSD QQ notification diagnostic" &&
                first != "FocuSD QQ 通知诊断")
            {
                return false;
            }
            for (int i = 1; i < texts.Count; i++)
            {
                string t = (texts[i] ?? "").Trim();
                if (t == "Local channel test; this is not a chat message." ||
                    t == "这是本机通道测试，不是聊天消息。") return true;
            }
            return false;
        }

        public static ParsedNotification Parse(IList<string> rawTexts)
        {
            var normalized = new List<string>();
            if (rawTexts != null)
            {
                for (int i = 0; i < rawTexts.Count; i++)
                {
                    normalized.Add(TextProcessing.Normalize(rawTexts[i]));
                }
            }

            string sender;
            string body;
            int firstNonEmpty = -1;
            for (int i = 0; i < normalized.Count; i++)
            {
                if (normalized[i].Length > 0) { firstNonEmpty = i; break; }
            }
            if (firstNonEmpty < 0)
            {
                sender = "QQ"; body = "";
            }
            else
            {
                var bodyParts = new List<string>();
                if (normalized.Count >= 2 && firstNonEmpty == 0)
                {
                    // Standard toast layout: first text element is the title/sender.
                    sender = normalized[0];
                    for (int i = 1; i < normalized.Count; i++)
                    {
                        if (normalized[i].Length > 0) bodyParts.Add(normalized[i]);
                    }
                }
                else
                {
                    var nonEmpty = new List<string>();
                    for (int i = firstNonEmpty; i < normalized.Count; i++)
                    {
                        if (normalized[i].Length > 0) nonEmpty.Add(normalized[i]);
                    }
                    if (nonEmpty.Count <= 1)
                    {
                        sender = "QQ";
                        bodyParts.Add(nonEmpty[0]);
                    }
                    else
                    {
                        sender = nonEmpty[0];
                        for (int i = 1; i < nonEmpty.Count; i++) bodyParts.Add(nonEmpty[i]);
                    }
                }
                if (sender == "QQ" && bodyParts.Count == 0) body = "";
                else
                {
                    // A toast sometimes repeats the sender as its first body line,
                    // or prefixes the body with "sender:". Remove only an exact repeat.
                    if (bodyParts.Count > 1 && string.Equals(bodyParts[0], sender, StringComparison.Ordinal))
                    {
                        bodyParts.RemoveAt(0);
                    }
                    body = string.Join(" ", bodyParts.ToArray());
                    if (body.StartsWith(sender + ": ", StringComparison.OrdinalIgnoreCase))
                        body = body.Substring(sender.Length + 2);
                    else if (body.StartsWith(sender + ":", StringComparison.OrdinalIgnoreCase))
                        body = body.Substring(sender.Length + 1).TrimStart();
                    else if (body.StartsWith(sender + "：", StringComparison.Ordinal))
                        body = body.Substring(sender.Length + 1).TrimStart();
                }
            }

            body = TextProcessing.Normalize(body);
            string full = body.Length == 0 ? "发来一条新消息" : body;
            var parsed = new ParsedNotification();
            parsed.Sender = TextProcessing.LimitSender(sender, 24);
            parsed.FullMessage = full;
            parsed.Message = TextProcessing.BuildPreview(full, TextProcessing.PreviewLimit);
            return parsed;
        }
    }

    public static class Log
    {
        private static readonly object Gate = new object();

        public static string LogPath { get { return Path.Combine(AppPaths.DataDirectory, "last-run.log"); } }

        public static void Info(string message)
        {
            Write("INFO", message, null);
        }

        public static void Warn(string message)
        {
            Write("WARN", message, null);
        }

        public static void Error(string message, Exception ex)
        {
            string detail = null;
            if (ex != null)
            {
                detail = ex.GetType().Name + ": " + ex.Message;
                if (!string.IsNullOrEmpty(ex.StackTrace))
                {
                    string[] frames = ex.StackTrace.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (frames.Length > 0) detail += " | " + frames[0].Trim();
                }
            }
            Write("ERROR", message, detail);
        }

        private static void Write(string level, string message, string detail)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(AppPaths.DataDirectory);
                    string path = LogPath;
                    try
                    {
                        if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
                        {
                            string old = Path.Combine(AppPaths.DataDirectory, "last-run.old.log");
                            File.Copy(path, old, true);
                            File.Delete(path);
                        }
                    }
                    catch { }
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                                  " [" + level + "] " + (message ?? "");
                    if (!string.IsNullOrEmpty(detail)) line += " | " + detail;
                    File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }

    public static class AppPaths
    {
        public static string DataDirectory
        {
            get
            {
                string overridden = Environment.GetEnvironmentVariable("QQLIGHTNOTIFY_DATA_DIR");
                if (!string.IsNullOrWhiteSpace(overridden)) return overridden;
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(local, "QQLightNotify");
            }
        }

        public static string ConfigPath { get { return Path.Combine(DataDirectory, "config.json"); } }

        public static string ExecutablePath
        {
            get { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        }
    }

    /// <summary>
    /// Optional isolation suffix for automated tests (environment variable
    /// QQLIGHTNOTIFY_INSTANCE_SUFFIX). Normal launches have no suffix.
    /// </summary>
    public static class InstanceNaming
    {
        public static string Suffix
        {
            get
            {
                string raw = Environment.GetEnvironmentVariable("QQLIGHTNOTIFY_INSTANCE_SUFFIX");
                if (string.IsNullOrWhiteSpace(raw)) return "";
                var sb = new StringBuilder();
                for (int i = 0; i < raw.Length && sb.Length < 24; i++)
                {
                    char c = raw[i];
                    if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                        sb.Append(c);
                }
                return sb.Length == 0 ? "" : "." + sb.ToString();
            }
        }
    }

    public static class ConfigStore
    {
        public static AppConfig Load()
        {
            try
            {
                if (!File.Exists(AppPaths.ConfigPath)) return AppConfig.CreateDefault();
                byte[] raw = File.ReadAllBytes(AppPaths.ConfigPath);
                int offset = 0;
                // Notepad and some editors may save a UTF-8 BOM; JSON readers reject it.
                if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF) offset = 3;
                using (var ms = new MemoryStream(raw, offset, raw.Length - offset, false, true))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppConfig));
                    var cfg = serializer.ReadObject(ms) as AppConfig;
                    if (cfg == null) return AppConfig.CreateDefault();
                    cfg.Normalize();
                    return cfg;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Config could not be read; defaults are being used (" + ex.GetType().Name + ").");
                return AppConfig.CreateDefault();
            }
        }

        public static void Save(AppConfig config)
        {
            try
            {
                config.Normalize();
                Directory.CreateDirectory(AppPaths.DataDirectory);
                var serializer = new DataContractJsonSerializer(typeof(AppConfig));
                using (var ms = new MemoryStream())
                {
                    serializer.WriteObject(ms, config);
                    string path = AppPaths.ConfigPath;
                    string tmp = path + ".tmp";
                    File.WriteAllBytes(tmp, ms.ToArray());
                    if (File.Exists(path))
                    {
                        try { File.Replace(tmp, path, null); }
                        catch
                        {
                            File.Copy(tmp, path, true);
                            File.Delete(tmp);
                        }
                    }
                    else
                    {
                        File.Move(tmp, path);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not save settings", ex);
            }
        }
    }

    public static class StartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "QQLightNotify";

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return false;
                    if (enabled)
                    {
                        string value = "\"" + AppPaths.ExecutablePath + "\" --background";
                        key.SetValue(ValueName, value, RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Could not update auto-start entry", ex);
                return false;
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    object v = key.GetValue(ValueName);
                    return v is string && !string.IsNullOrWhiteSpace((string)v);
                }
            }
            catch { return false; }
        }
    }

    public class CapturedNotification
    {
        public string Id { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public IList<string> Texts { get; set; }
    }

    /// <summary>
    /// Stateful dedupe layer around the Windows listener. Keeping this separate
    /// from WinRT makes the "no replay / new only / update in place" rules easy
    /// to unit test.
    /// </summary>
    public class NotificationTracker
    {
        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _seenOrder = new Queue<string>();
        private bool _baselineDone;

        public bool BaselineDone { get { return _baselineDone; } }

        public List<NotificationItem> Process(IList<CapturedNotification> batch)
        {
            var candidates = new List<Candidate>();
            var batchKeys = new HashSet<string>(StringComparer.Ordinal);
            if (batch != null)
            {
                for (int i = 0; i < batch.Count; i++)
                {
                    CapturedNotification c = batch[i];
                    if (c == null || c.Texts == null || c.Texts.Count == 0) continue;
                    if (NotificationParser.IsKnownDiagnostic(c.Texts)) continue;
                    var cleanTexts = new List<string>(c.Texts);
                    string joined = string.Join("\u001F", cleanTexts.ToArray());
                    string key = (c.Id ?? "") + "|" + c.CreatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture) + "|" +
                                 TextProcessing.Fingerprint(joined);
                    if (_seen.Contains(key) || !batchKeys.Add(key)) continue;
                    var cand = new Candidate();
                    cand.Key = key;
                    cand.Id = c.Id ?? "";
                    cand.CreatedAt = c.CreatedAt;
                    cand.Texts = cleanTexts;
                    candidates.Add(cand);
                }
            }

            var result = new List<NotificationItem>();
            if (!_baselineDone)
            {
                foreach (Candidate c in candidates) Remember(c.Key);
                _baselineDone = true;
                Log.Info("Notification baseline established. Existing QQ notifications are not replayed.");
                return result;
            }

            candidates.Sort(delegate(Candidate a, Candidate b)
            {
                int cmp = a.CreatedAt.CompareTo(b.CreatedAt);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.Id, b.Id);
            });
            foreach (Candidate c in candidates)
            {
                if (!Remember(c.Key)) continue;
                ParsedNotification parsed = NotificationParser.Parse(c.Texts);
                var item = new NotificationItem();
                item.Key = c.Key;
                item.Id = c.Id;
                item.Sender = parsed.Sender;
                item.Message = parsed.Message;
                item.FullMessage = parsed.FullMessage;
                item.CreatedAt = c.CreatedAt;
                result.Add(item);
            }
            return result;
        }

        private bool Remember(string key)
        {
            if (!_seen.Add(key)) return false;
            _seenOrder.Enqueue(key);
            while (_seenOrder.Count > 4000)
            {
                string old = _seenOrder.Dequeue();
                _seen.Remove(old);
            }
            return true;
        }

        private class Candidate
        {
            public string Key;
            public string Id;
            public DateTimeOffset CreatedAt;
            public List<string> Texts;
        }
    }
}
