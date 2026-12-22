using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace QQLightNotify
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool background = false;
            bool explicitBackground = false;
            bool testRequested = false;
            string testSender = null;
            string testMessage = null;
            string renderDirectory = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (string.Equals(a, "--background", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "/background", StringComparison.OrdinalIgnoreCase))
                {
                    background = true;
                    explicitBackground = true;
                }
                else if (string.Equals(a, "--test", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "/test", StringComparison.OrdinalIgnoreCase))
                {
                    testRequested = true;
                    if (i + 1 < args.Length) testSender = args[++i];
                    if (i + 1 < args.Length) testMessage = args[++i];
                }
                else if (string.Equals(a, "--render-demo", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length) renderDirectory = args[++i];
                }
            }
            bool startInBackground = background || testRequested || !string.IsNullOrEmpty(renderDirectory);

            string mutexName = "Local\\QQLightNotify.Instance." + Process.GetCurrentProcess().SessionId + InstanceNaming.Suffix;
            bool createdNew;
            using (var mutex = new Mutex(true, mutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // A second launch is a request to bring up the existing instance.
                    if (testRequested)
                    {
                        string cmd = "TEST\t" + AppController.EncodeBase64(testSender ?? "") + "\t" +
                                     AppController.EncodeBase64(testMessage ?? "");
                        if (!AppController.SendCommand(cmd))
                        {
                            ShowStartupError("QQ 轻提醒正在启动，请稍等片刻后再试一次。");
                        }
                    }
                    else if (!explicitBackground)
                    {
                        if (!AppController.SendCommand("SHOW_SETTINGS"))
                        {
                            ShowStartupError("QQ 轻提醒已经在运行，请从系统托盘中打开设置。");
                        }
                    }
                    return 0;
                }

                try
                {
                    var app = new Application();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    AppController controller = null;
                    app.Startup += delegate
                    {
                        try
                        {
                            controller = new AppController(startInBackground, testSender, testMessage, renderDirectory);
                            controller.Start();
                        }
                        catch (Exception ex)
                        {
                            Log.Error("Application startup failed", ex);
                            ShowStartupError("启动失败：" + ex.Message);
                            app.Shutdown(1);
                        }
                    };
                    app.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e)
                    {
                        Log.Error("Unhandled UI exception", e.Exception);
                        e.Handled = true;
                    };
                    app.SessionEnding += delegate
                    {
                        try { if (controller != null) controller.ExitApplication(); } catch { }
                    };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                    {
                        Log.Error("Unhandled domain exception", e.ExceptionObject as Exception);
                    };
                    app.Run();
                    return 0;
                }
                catch (Exception ex)
                {
                    Log.Error("Fatal startup error", ex);
                    ShowStartupError("启动失败：" + ex.Message);
                    return 1;
                }
                finally
                {
                    GC.KeepAlive(mutex);
                }
            }
        }

        private static void ShowStartupError(string message)
        {
            try
            {
                MessageBox.Show(message, "QQ 轻提醒", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch { }
        }
    }
}
