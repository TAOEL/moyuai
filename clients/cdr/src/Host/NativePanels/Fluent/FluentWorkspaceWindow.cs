using System;
using System.Windows;

namespace Moyu.Cdr.Host.NativePanels.Fluent
{
    /// <summary>
    /// 承载 FluentWorkspacePanel 的独立窗口：工具栏「工作台」图标点击后打开，重复点击复用同一实例。
    /// </summary>
    internal sealed class FluentWorkspaceWindow : Window
    {
        private static FluentWorkspaceWindow? _instance;

        private readonly NativePanelThemeMode _theme;

        private FluentWorkspaceWindow()
        {
            _theme = NativePanelResourceLoader.CurrentTheme;

            Title = "墨鱼 AI 工作台";
            Width = 1000;
            Height = 780;
            MinWidth = 860;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            UseLayoutRounding = true;
            // CorelDRAW 主窗口常年最大化，普通窗口会被压在下面；面板要浮在宿主之上才看得见。
            Topmost = true;

            // 窗口自身也要合并令牌，否则 Background 取不到 MoyuBgBase 会露白底。
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = FluentThemeResources.CurrentSource });
            SetResourceReference(BackgroundProperty, "MoyuBgBase");

            Content = new FluentWorkspacePanel();
        }

        public static void ShowOrActivate()
        {
            LogMarker("show-request");
            try
            {
                ShowOrActivateCore();
            }
            catch (Exception ex)
            {
                // CDR 里没有调试器，异常必须落盘，否则表现只是"点了没反应"。
                WriteFailureLog(ex);
            }
        }

        private static void ShowOrActivateCore()
        {
            // 用户在 CDR 里切了深浅色：旧窗口用的是另一套字典，直接重建，避免半深半浅。
            if (_instance != null && _instance._theme != NativePanelResourceLoader.CurrentTheme)
            {
                var stale = _instance;
                _instance = null;
                stale.Close();
            }

            if (_instance != null)
            {
                if (_instance.WindowState == WindowState.Minimized)
                {
                    _instance.WindowState = WindowState.Normal;
                }

                _instance.Activate();
                return;
            }

            _instance = new FluentWorkspaceWindow();
            LogMarker("instance-created");
            _instance.Closed += (sender, args) =>
            {
                if (ReferenceEquals(_instance, sender))
                {
                    _instance = null;
                }
            };
            _instance.Show();
            LogMarker("shown:visible=" + _instance.IsVisible + ";hwnd=" + _instance.GetHashCode());
        }

        private static void WriteFailureLog(Exception ex)
        {
            LogMarker("error: " + ex);
        }

        // CDR 里没有调试器：入口是否被点到、抛没抛异常，只能靠落盘文件判断。
        internal static void LogMarker(string text)
        {
            try
            {
                var directory = System.IO.Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                    "Moyu.Cdr",
                    "Logs");
                System.IO.Directory.CreateDirectory(directory);
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(directory, "fluent-workspace.log"),
                    DateTimeOffset.Now.ToString("O") + " " + text + System.Environment.NewLine);
            }
            catch
            {
                // 日志写不进去也不能让点击变成崩溃。
            }
        }
    }
}
