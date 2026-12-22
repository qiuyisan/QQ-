using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace QQLightNotify
{
    public class MonitorState
    {
        public UserNotificationListenerAccessStatus Access { get; set; }
        public bool IsInitialized { get; set; }
        public bool BaselineDone { get; set; }
        public string ErrorMessage { get; set; }
        public int CapturedCount { get; set; }
        public DateTime? LastArrival { get; set; }
    }

    /// <summary>
    /// Polls Windows' official notification listener. It does not touch QQ's
    /// process, window, files or database. Only notifications whose app identity
    /// is QQ are considered.
    /// </summary>
    public class NotificationMonitor : IDisposable
    {
        private UserNotificationListener _listener;
        private CancellationTokenSource _cts;
        private readonly NotificationTracker _tracker = new NotificationTracker();
        private UserNotificationListenerAccessStatus _access = UserNotificationListenerAccessStatus.Unspecified;
        private string _errorMessage;
        private string _lastStateSignature = "";
        private int _capturedCount;
        private DateTime? _lastArrival;
        private bool _disposed;
        private bool _sourceIndexUnavailableLogged;
        private readonly HashSet<long> _unresolvedSourceLogged = new HashSet<long>();
        private readonly HashSet<uint> _unreadableNotificationLogged = new HashSet<uint>();

        public event Action<MonitorState> StateChanged;
        public event Action<NotificationItem> NotificationArrived;

        public UserNotificationListenerAccessStatus Access { get { return _access; } }
        public bool BaselineDone { get { return _tracker.BaselineDone; } }

        public MonitorState Snapshot()
        {
            var s = new MonitorState();
            s.Access = _access;
            s.IsInitialized = _listener != null;
            s.BaselineDone = _tracker.BaselineDone;
            s.ErrorMessage = _errorMessage;
            s.CapturedCount = _capturedCount;
            s.LastArrival = _lastArrival;
            return s;
        }

        public async Task InitializeAsync(bool requestIfUnspecified)
        {
            if (_listener != null || _disposed) return;
            try
            {
                _listener = UserNotificationListener.Current;
                _access = _listener.GetAccessStatus();
                Log.Info("Notification listener initialized. Access=" + _access + ".");
                if (_access == UserNotificationListenerAccessStatus.Unspecified && requestIfUnspecified)
                {
                    _access = await _listener.RequestAccessAsync().AsTask();
                    Log.Info("Notification access request finished. Access=" + _access + ".");
                }
            }
            catch (Exception ex)
            {
                _errorMessage = FriendlyError(ex);
                Log.Error("Notification listener initialization failed", ex);
            }
            PublishStateIfChanged();
            if (_listener != null)
            {
                if (_cts == null) _cts = new CancellationTokenSource();
                var ignored = PollLoopAsync(_cts.Token);
            }
        }

        public async Task<UserNotificationListenerAccessStatus> RequestAccessAsync()
        {
            if (_listener == null) return _access;
            try
            {
                _access = await _listener.RequestAccessAsync().AsTask();
                _errorMessage = null;
                Log.Info("Manual notification access request finished. Access=" + _access + ".");
            }
            catch (Exception ex)
            {
                _errorMessage = FriendlyError(ex);
                Log.Error("Notification access request failed", ex);
            }
            PublishStateIfChanged();
            return _access;
        }

        private async Task PollLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested && !_disposed)
            {
                try
                {
                    if (_listener != null)
                    {
                        _access = _listener.GetAccessStatus();
                        if (_access == UserNotificationListenerAccessStatus.Allowed)
                        {
                            var notifications = await _listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask();
                            _errorMessage = null;
                            ProcessSnapshot(notifications);
                        }
                    }
                    PublishStateIfChanged();
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    string friendly = FriendlyError(ex);
                    if (_errorMessage != friendly)
                    {
                        _errorMessage = friendly;
                        Log.Error("Reading system notifications failed", ex);
                    }
                    PublishStateIfChanged();
                }
                try { await Task.Delay(500, token); }
                catch (OperationCanceledException) { break; }
            }
        }

        private void ProcessSnapshot(IReadOnlyList<UserNotification> notifications)
        {
            var batch = new List<CapturedNotification>();
            Dictionary<long, string> sourceMap = null;
            bool sourceMapTried = false;
            int unresolvedSources = 0;
            if (notifications != null)
            {
                foreach (UserNotification n in notifications)
                {
                    try
                    {
                        if (n == null) continue;
                        long notificationId = (long)n.Id;
                        if (!sourceMapTried)
                        {
                            sourceMapTried = true;
                            sourceMap = NotificationSourceIndex.ReadAppIdsByNotificationId(NotificationSourceIndex.DatabasePath);
                            if (sourceMap == null)
                            {
                                if (!_sourceIndexUnavailableLogged)
                                {
                                    _sourceIndexUnavailableLogged = true;
                                    Log.Warn("Windows notification source index is unavailable; AppInfo fallback is being used.");
                                }
                            }
                            else _sourceIndexUnavailableLogged = false;
                        }

                        bool sourceResolved = false;
                        bool isQQ = false;
                        string primaryId;
                        if (sourceMap != null && sourceMap.TryGetValue(notificationId, out primaryId))
                        {
                            // For a Win32 app such as QQ the handler PrimaryId is "QQ".
                            sourceResolved = true;
                            isQQ = QQAppMatcher.Matches(primaryId, null);
                        }
                        else
                        {
                            // Packaged apps expose AppInfo normally. On Windows 10,
                            // AppInfo throws NotImplementedException for Win32 apps
                            // in an unpackaged desktop process; the source index above
                            // handles those. This fallback also covers a missing DB.
                            try
                            {
                                var appInfo = n.AppInfo;
                                if (appInfo != null)
                                {
                                    string aumid = null;
                                    string displayName = null;
                                    try { aumid = appInfo.AppUserModelId; } catch { }
                                    try { displayName = appInfo.DisplayInfo != null ? appInfo.DisplayInfo.DisplayName : null; } catch { }
                                    if (!string.IsNullOrEmpty(aumid) || !string.IsNullOrEmpty(displayName))
                                    {
                                        sourceResolved = true;
                                        isQQ = QQAppMatcher.Matches(aumid, displayName);
                                    }
                                }
                            }
                            catch (NotImplementedException) { }
                            catch (Exception ex)
                            {
                                Log.Warn("AppInfo could not be read for notification " + notificationId + " (" + ex.GetType().Name + ").");
                            }
                        }

                        if (!sourceResolved)
                        {
                            unresolvedSources++;
                            if (_unresolvedSourceLogged.Add(notificationId))
                                Log.Warn("Notification source could not be resolved yet; it will be retried.");
                            continue;
                        }
                        if (!isQQ) continue;

                        var texts = new List<string>();
                        var winrtNotification = n.Notification;
                        var visual = winrtNotification != null ? winrtNotification.Visual : null;
                        if (visual != null)
                        {
                            NotificationBinding generic = null;
                            try { generic = visual.GetBinding(KnownNotificationBindings.ToastGeneric); } catch { }
                            if (generic != null) ReadBindingTexts(generic, texts);
                            if (texts.Count == 0)
                            {
                                try
                                {
                                    foreach (NotificationBinding binding in visual.Bindings)
                                    {
                                        ReadBindingTexts(binding, texts);
                                        if (texts.Count > 0) break;
                                    }
                                }
                                catch { }
                            }
                        }
                        if (texts.Count == 0) continue;
                        var captured = new CapturedNotification();
                        captured.Id = n.Id.ToString();
                        captured.CreatedAt = n.CreationTime;
                        captured.Texts = texts;
                        batch.Add(captured);
                    }
                    catch (Exception ex)
                    {
                        if (_unreadableNotificationLogged.Add(n != null ? n.Id : 0))
                            Log.Error("One notification could not be read", ex);
                    }
                }
            }

            if (unresolvedSources > 0 && sourceMap == null)
            {
                _errorMessage = "无法识别通知来源。请确认 Windows 通知服务正常，或重新启动本程序。";
            }

            List<NotificationItem> fresh = _tracker.Process(batch);
            foreach (NotificationItem item in fresh)
            {
                _capturedCount++;
                _lastArrival = DateTime.Now;
                Log.Info("New QQ notification captured.");
                var handler = NotificationArrived;
                if (handler != null)
                {
                    try { handler(item); }
                    catch (Exception ex) { Log.Error("Notification handler failed", ex); }
                }
            }
        }

        private static void ReadBindingTexts(NotificationBinding binding, List<string> texts)
        {
            if (binding == null) return;
            try
            {
                var elements = binding.GetTextElements();
                if (elements == null) return;
                foreach (var textElement in elements)
                {
                    if (textElement == null) continue;
                    string text = null;
                    try { text = textElement.Text; } catch { }
                    if (!string.IsNullOrEmpty(text)) texts.Add(text);
                }
            }
            catch { }
        }

        private void PublishStateIfChanged()
        {
            string signature = (_listener != null) + "|" + _access + "|" + _tracker.BaselineDone + "|" +
                               (_errorMessage ?? "") + "|" + _capturedCount;
            if (signature == _lastStateSignature) return;
            _lastStateSignature = signature;
            var handler = StateChanged;
            if (handler != null)
            {
                try { handler(Snapshot()); }
                catch (Exception ex) { Log.Error("Monitor state handler failed", ex); }
            }
        }

        private static string FriendlyError(Exception ex)
        {
            int hr = ex.HResult;
            if (hr == unchecked((int)0x80070490))
                return "QQ 通知通道尚未就绪（0x80070490）。请先打开 QQ 并检查系统通知设置。";
            if (hr == unchecked((int)0x80070005))
                return "Windows 拒绝读取系统通知（0x80070005）。请检查系统通知访问权限。";
            if (ex is UnauthorizedAccessException) return "Windows 拒绝读取系统通知，请检查通知访问权限。";
            return "暂时无法读取 Windows 通知（" + ex.GetType().Name + "）。程序会自动重试。";
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { if (_cts != null) _cts.Cancel(); } catch { }
            try { if (_cts != null) _cts.Dispose(); } catch { }
            _cts = null;
        }
    }
}
