using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Moyu.Cdr.Host.NativePanels.Fluent.Auth
{
    /// <summary>
    /// 登录弹窗的落盘日志。
    /// CDR 是宿主进程，没有调试器可用，弹窗打不开或点了没反应时只能靠这个文件判断原因。
    /// </summary>
    internal static class AuthLog
    {
        private static readonly object Sync = new object();

        public static void Log(string text)
        {
            try
            {
                lock (Sync)
                {
                    // 必须写 System.Environment：Host 自己有个 Environment 命名空间，直接写会被遮蔽。
                    var directory = Path.Combine(
                        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                        "Moyu.Cdr",
                        "Logs");
                    Directory.CreateDirectory(directory);
                    File.AppendAllText(
                        Path.Combine(directory, "fluent-auth.log"),
                        DateTimeOffset.Now.ToString("O") + " " + text + System.Environment.NewLine);
                }
            }
            catch
            {
                // 日志写不进去不能反过来把登录流程弄崩。
            }
        }

        public static void LogException(string text, Exception exception)
        {
            Log(text + ": " + exception);
        }
    }

    /// <summary>
    /// 弹窗的唯一入口：保证同一时刻只有一个登录窗，主题切换后重建，避免半深半浅。
    /// </summary>
    internal static class FluentAuthWindowController
    {
        private static FluentAuthWindow? _instance;
        private static NativePanelThemeMode _theme;

        public static void Show(AuthView view, EventHandler? onAuthenticated)
        {
            try
            {
                ShowCore(view, onAuthenticated);
            }
            catch (Exception exception)
            {
                AuthLog.LogException("show failed", exception);
                // 弹窗都起不来时，至少让用户知道发生了什么，而不是“点了没反应”。
                MessageBox.Show(
                    "登录窗口打不开，请重启 CorelDRAW 后再试。\n详细信息已写入 fluent-auth.log。",
                    "墨鱼 AI",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private static void ShowCore(AuthView view, EventHandler? onAuthenticated)
        {
            var theme = NativePanelResourceLoader.CurrentTheme;
            if (_instance != null && _theme != theme)
            {
                var stale = _instance;
                _instance = null;
                stale.Close();
            }

            if (_instance == null)
            {
                _instance = new FluentAuthWindow();
                _theme = theme;
                _instance.Closed += (sender, args) =>
                {
                    if (ReferenceEquals(_instance, sender))
                    {
                        _instance = null;
                    }
                };
                AuthLog.Log("instance created, theme=" + theme);
            }

            if (onAuthenticated != null)
            {
                _instance.Authenticated -= onAuthenticated;
                _instance.Authenticated += onAuthenticated;
            }

            _instance.ShowView(view);

            if (!_instance.IsVisible)
            {
                _instance.Show();
            }

            if (_instance.WindowState == WindowState.Minimized)
            {
                _instance.WindowState = WindowState.Normal;
            }

            _instance.Activate();
            CenterOnOwner(_instance);
            AuthLog.Log("shown view=" + view);
        }

        // 多屏时 WindowStartupLocation=CenterOwner 只在 Owner 有效时生效；
        // CDR 的主窗口句柄不一定是 WPF 窗口，这里再兜一次屏幕居中。
        private static void CenterOnOwner(Window window)
        {
            if (window.Owner != null)
            {
                return;
            }

            var area = SystemParameters.WorkArea;
            window.Left = area.Left + (area.Width - window.ActualWidth) / 2;
            window.Top = area.Top + (area.Height - window.ActualHeight) / 2;
        }

        /// <summary>登录成功后刷新账号面板用；外部只关心“状态变了”。</summary>
        public static void CloseIfOpen()
        {
            var instance = _instance;
            if (instance == null)
            {
                return;
            }

            if (instance.Dispatcher.CheckAccess())
            {
                instance.Close();
                return;
            }

            instance.Dispatcher.BeginInvoke(new Action(instance.Close), DispatcherPriority.Normal);
        }
    }
}
