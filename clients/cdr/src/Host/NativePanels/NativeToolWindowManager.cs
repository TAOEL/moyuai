using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using Moyu.Cdr.Host.NativePanels.Panels;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Host.NativePanels
{
    public static class NativeToolWindowManager
    {
        public const string ConvertText = "convertText";
        public const string CenterObjects = "centerObjects";
        public const string CleanupRedundant = "cleanupRedundant";
        public const string NormalizeSize = "normalizeSize";
        public const string BatchExport = "batchExport";
        public const string BatchLayout = "batchLayout";
        public const string BannerBatchMaker = "bannerBatchMaker";
        public const string FontManagement = "fontManagement";
        public const string BatchReplaceFont = "batchReplaceFont";
        public const string SmartTranslate = "smartTranslate";
        public const string Account = "account";

        private static readonly IPluginConfigStore s_configStore = new JsonPluginConfigStore();
        private static readonly ILogger s_logger = new FileLogger();
        private static NativeToolWindow? s_activeWindow;
        private static string? s_activeKey;
        private static string? s_activeTitle;
        private static readonly List<NativeToolWindow> s_windows = new List<NativeToolWindow>();

        public static NativePanelThemeMode Theme => NativePanelResourceLoader.CurrentTheme;

        public static void SetTheme(NativePanelThemeMode theme)
        {
            if (NativePanelResourceLoader.CurrentTheme == theme)
            {
                return;
            }

            NativePanelResourceLoader.SetTheme(theme);

            foreach (var window in EnumerateKnownToolWindows().ToList())
            {
                if (window.IsVisible)
                {
                    window.RefreshTheme(theme);
                }
            }
        }

        public static void OpenTool(string key, string title)
        {
            OpenTool(key, title, null);
        }

        public static void OpenTool(string key, string title, Window? anchorWindow)
        {
            OpenTool(key, title, anchorWindow, true);
        }

        public static bool IsRetiredTool(string key)
        {
            // “AI 智能文字识别”已从菜单/设置/命令入口移除；旧配置或旧命令
            // 仍可能带 smartTranslate，这里直接拒绝，避免打开一个空壳面板。
            return string.Equals(key, SmartTranslate, StringComparison.Ordinal);
        }

        public static void OpenTool(string key, string title, Window? anchorWindow, bool closeDifferentTools)
        {
            if (IsRetiredTool(key))
            {
                s_logger.Warn("Native tool window request rejected for retired tool: key=" + key);
                return;
            }

            var stopwatch = Stopwatch.StartNew();
            SyncActiveWindowFromApplicationWindows();
            s_logger.Info("Native tool window open requested: key=" + key + ", title=" + title + ", activeKey=" + (s_activeKey ?? string.Empty));

            if (ActivateIfSame(key, anchorWindow))
            {
                stopwatch.Stop();
                s_logger.Info("Native tool window activated existing instance: " + key + ", elapsedMs=" + stopwatch.ElapsedMilliseconds);
                return;
            }

            if (closeDifferentTools)
            {
                CloseDifferentToolWindows(key);
            }
            var content = CreateContent(key, title);
            var config = s_configStore.Load();
            var window = new NativeToolWindow(
                key,
                title,
                content,
                "就绪",
                config,
                s_configStore);
            window.Closed += OnWindowClosed;
            s_windows.Add(window);
            TryAttachOwner(window);

            if (ShouldPositionNearAnchor(anchorWindow))
            {
                PositionNearAnchor(window, anchorWindow);
            }

            window.Show();

            if (ShouldPositionNearAnchor(anchorWindow))
            {
                PositionNearAnchor(window, anchorWindow);
            }

            window.Activate();
            s_activeWindow = window;
            s_activeKey = key;
            s_activeTitle = title;
            stopwatch.Stop();
            s_logger.Info("Native tool window opened: " + key + ", elapsedMs=" + stopwatch.ElapsedMilliseconds);
        }

        public static void CloseCurrent()
        {
            if (s_activeWindow == null)
            {
                return;
            }

            var window = s_activeWindow;
            var key = s_activeKey;
            s_activeWindow = null;
            s_activeKey = null;
            s_activeTitle = null;

            try
            {
                window.Closed -= OnWindowClosed;
                window.Close();
                s_windows.Remove(window);
                s_logger.Info("Native tool window closed before switching: " + (key ?? string.Empty));
            }
            catch (Exception ex)
            {
                s_logger.Error("Native tool window close failed before switching: " + (key ?? string.Empty), ex);
            }
        }

        private static bool ActivateIfSame(string key, Window? anchorWindow)
        {
            SyncActiveWindowFromApplicationWindows();
            var window = FindKnownWindow(key);
            if (window == null)
            {
                return false;
            }

            s_activeWindow = window;
            s_activeKey = window.ToolKey;
            s_activeTitle = window.Title;

            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            if (ShouldPositionNearAnchor(anchorWindow))
            {
                PositionNearAnchor(window, anchorWindow);
            }

            window.Activate();
            return true;
        }

        private static void SyncActiveWindowFromApplicationWindows()
        {
            s_windows.RemoveAll(window => !window.IsVisible);
            if (s_activeWindow != null && s_activeWindow.IsVisible)
            {
                return;
            }

            s_activeWindow = null;
            s_activeKey = null;
            s_activeTitle = null;

            var application = Application.Current;
            if (application == null)
            {
                return;
            }

            foreach (Window window in application.Windows)
            {
                if (window is NativeToolWindow nativeWindow && nativeWindow.IsVisible)
                {
                    if (!s_windows.Contains(nativeWindow))
                    {
                        s_windows.Add(nativeWindow);
                    }

                    s_activeWindow = nativeWindow;
                    s_activeKey = nativeWindow.ToolKey;
                    s_activeTitle = nativeWindow.Title;
                    s_logger.Info("Native tool window state recovered from Application.Windows: " + s_activeKey);
                }
            }
        }

        private static NativeToolWindow? FindKnownWindow(string key)
        {
            foreach (var window in EnumerateKnownToolWindows())
            {
                if (window.IsVisible && string.Equals(window.ToolKey, key, StringComparison.Ordinal))
                {
                    return window;
                }
            }

            return null;
        }

        private static void CloseDifferentToolWindows(string nextKey)
        {
            SyncActiveWindowFromApplicationWindows();

            var closed = 0;
            foreach (var window in EnumerateKnownToolWindows().ToList())
            {
                if (!window.IsVisible || string.Equals(window.ToolKey, nextKey, StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    window.Closed -= OnWindowClosed;
                    window.Close();
                    closed++;
                    s_logger.Info("Native tool window closed before switching: " + window.ToolKey);
                }
                catch (Exception ex)
                {
                    s_logger.Error("Native tool window close failed before switching: " + window.ToolKey, ex);
                }
                finally
                {
                    s_windows.Remove(window);
                }
            }

            if (closed > 0)
            {
                s_logger.Info("Native tool window switch cleanup closed window count=" + closed + ", nextKey=" + nextKey);
            }

            if (s_activeWindow != null && !string.Equals(s_activeKey, nextKey, StringComparison.Ordinal))
            {
                s_activeWindow = null;
                s_activeKey = null;
                s_activeTitle = null;
            }
        }

        private static IEnumerable<NativeToolWindow> EnumerateKnownToolWindows()
        {
            foreach (var window in s_windows.ToList())
            {
                if (window != null)
                {
                    yield return window;
                }
            }

            var application = Application.Current;
            if (application == null)
            {
                yield break;
            }

            foreach (Window window in application.Windows)
            {
                if (window is NativeToolWindow nativeWindow && !s_windows.Contains(nativeWindow))
                {
                    s_windows.Add(nativeWindow);
                    yield return nativeWindow;
                }
            }
        }

        private static UIElement CreateContent(string key, string title)
        {
            switch (key)
            {
                case ConvertText:
                    return new ConvertTextPanel();
                case CenterObjects:
                    return new CenterPanel();
                case CleanupRedundant:
                    return new CleanupPanel();
                case NormalizeSize:
                    return new NormalizePanel();
                case BatchExport:
                    return new BatchExportPanel();
                case BatchLayout:
                    return new BatchLayoutPanel();
                case BannerBatchMaker:
                    return new BannerBatchMakerPanel();
                case FontManagement:
                    return new FontManagerPanel();
                case BatchReplaceFont:
                    return new BatchReplaceFontPanel();
                case Account:
                    return new AccountPanel();
                default:
                    return new PlaceholderToolPanel(title);
            }
        }

        private static void PositionNearAnchor(Window window, Window? anchorWindow)
        {
            if (anchorWindow == null || !anchorWindow.IsVisible)
            {
                return;
            }

            var workArea = SystemParameters.WorkArea;
            var gap = 14;
            var visibleMargin = 80;
            var width = ReadWindowWidth(window);
            var height = ReadWindowHeight(window);
            var preferredLeft = anchorWindow.Left + anchorWindow.Width + gap;
            if (preferredLeft + width > workArea.Right - visibleMargin)
            {
                preferredLeft = anchorWindow.Left - width - gap;
            }

            var preferredTop = anchorWindow.Top + 16;
            var minLeft = workArea.Left - width + visibleMargin;
            var maxLeft = workArea.Right - visibleMargin;
            var minTop = workArea.Top;
            var maxTop = workArea.Bottom - height + visibleMargin;

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = Math.Max(minLeft, Math.Min(maxLeft, preferredLeft));
            window.Top = Math.Max(minTop, Math.Min(maxTop, preferredTop));
            var key = window is NativeToolWindow nativeWindow ? nativeWindow.ToolKey : string.Empty;
            s_logger.Info(
                "Native tool window positioned near tool panel: key=" + key
                + ", left=" + window.Left.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ", top=" + window.Top.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        private static bool ShouldPositionNearAnchor(Window? anchorWindow)
        {
            return anchorWindow != null && anchorWindow.IsVisible;
        }

        private static double ReadWindowWidth(Window window)
        {
            if (!double.IsNaN(window.ActualWidth) && window.ActualWidth > 0)
            {
                return window.ActualWidth;
            }

            if (!double.IsNaN(window.Width) && window.Width > 0)
            {
                return window.Width;
            }

            return 336;
        }

        private static double ReadWindowHeight(Window window)
        {
            if (!double.IsNaN(window.ActualHeight) && window.ActualHeight > 0)
            {
                return window.ActualHeight;
            }

            if (!double.IsNaN(window.Height) && window.Height > 0)
            {
                return window.Height;
            }

            return 560;
        }

        private static void TryAttachOwner(Window window)
        {
            try
            {
                var owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                if (owner != IntPtr.Zero)
                {
                    new WindowInteropHelper(window).Owner = owner;
                }
            }
            catch
            {
            }
        }

        private static void OnWindowClosed(object? sender, EventArgs e)
        {
            if (sender is NativeToolWindow window)
            {
                s_windows.Remove(window);
                s_logger.Info("Native tool window closed: " + window.ToolKey);
            }

            if (ReferenceEquals(sender, s_activeWindow))
            {
                s_activeWindow = null;
                s_activeKey = null;
                s_activeTitle = null;
            }
        }
    }
}
