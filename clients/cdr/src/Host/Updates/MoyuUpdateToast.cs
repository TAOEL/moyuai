using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Moyu.Cdr.Host.Updates
{
    // 把“后台发现新版 -> 弹卡片”这条线只接一次。
    // Dock 可能被关闭后重建，重复接事件会导致一次更新弹好几张卡片。
    internal static class MoyuUpdateNotifier
    {
        private static readonly object Gate = new object();
        private static bool s_wired;

        public static void EnsureWired(MoyuUpdateWatcher watcher)
        {
            if (watcher == null) return;
            lock (Gate)
            {
                if (s_wired) return;
                s_wired = true;
            }

            watcher.NewVersionFound += (sender, availability) => MoyuUpdateToast.Show(availability);
        }
    }

    // T4-09/C：后台发现新版本时，右下角弹一张小卡片（非模态，不挡画图）。
    // 刻意不用 MessageBox：模态框会卡住 CorelDRAW，用户正在描线时非常反感。
    internal sealed class MoyuUpdateToast : Window
    {
        private static readonly TimeSpan AutoCloseDelay = TimeSpan.FromSeconds(25);

        private static MoyuUpdateToast? s_current;

        private readonly DispatcherTimer _closeTimer;
        private readonly MoyuUpdateAvailability _availability;

        private MoyuUpdateToast(MoyuUpdateAvailability availability)
        {
            _availability = availability;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Opacity = 0;

            var title = new TextBlock
            {
                Text = "发现新版本 " + availability.LatestVersion,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF4, 0xF6))
            };

            var isExternal = availability.DownloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var subtitle = new TextBlock
            {
                Text = "当前 " + availability.CurrentVersion + "。" +
                       (availability.Mandatory ? "这是必须安装的更新，请尽快下载。" : isExternal
                           ? "网盘下载，下载后按提示手动安装，安装前请关闭 CorelDRAW。"
                           : "可到下载页获取安装包，安装前请先关闭 CorelDRAW。"),
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Width = 268,
                Margin = new Thickness(0, 6, 0, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xB0, 0xBC))
            };

            var openButton = CreateButton("立即查看", true);
            openButton.Click += (sender, args) => OpenDownloadPage();

            var laterButton = CreateButton("稍后", false);
            laterButton.Click += (sender, args) => Close();

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 12, 0, 0)
            };
            actions.Children.Add(openButton);
            actions.Children.Add(laterButton);

            var stack = new StackPanel();
            stack.Children.Add(title);
            stack.Children.Add(subtitle);
            stack.Children.Add(actions);

            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x21, 0x26)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x38, 0x40)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 14, 16, 14),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 3,
                    Direction = 270,
                    Opacity = 0.45,
                    Color = Colors.Black
                },
                Child = stack
            };

            Content = card;

            _closeTimer = new DispatcherTimer { Interval = AutoCloseDelay };
            _closeTimer.Tick += (sender, args) => Close();

            MouseEnter += (sender, args) => _closeTimer.Stop();
            MouseLeave += (sender, args) => _closeTimer.Start();
            Loaded += OnLoaded;
        }

        public static void Show(MoyuUpdateAvailability availability)
        {
            if (availability == null || string.IsNullOrWhiteSpace(availability.LatestVersion)) return;

            var previous = s_current;
            if (previous != null)
            {
                try { previous.Close(); } catch (Exception) { }
            }

            var toast = new MoyuUpdateToast(availability);
            s_current = toast;
            toast.Closed += (sender, args) =>
            {
                if (ReferenceEquals(s_current, toast)) s_current = null;
            };

            toast.Show();
            toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            toast._closeTimer.Start();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // 靠右下角显示，避开任务栏；比 Dock 略高一点，防止盖住 Dock 本身。
            var area = SystemParameters.WorkArea;
            Left = Math.Max(area.Left + 24, area.Right - ActualWidth - 24);
            Top = Math.Max(area.Top + 24, area.Bottom - ActualHeight - 72);
        }

        private static Button CreateButton(string text, bool primary)
        {
            var button = new Button
            {
                Content = text,
                Height = 28,
                MinWidth = 82,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                Cursor = Cursors.Hand,
                Foreground = primary
                    ? Brushes.White
                    : new SolidColorBrush(Color.FromRgb(0xC8, 0xCF, 0xD9)),
                Background = primary
                    ? new SolidColorBrush(Color.FromRgb(0x16, 0xB3, 0x6A))
                    : Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            return button;
        }

        private void OpenDownloadPage()
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(_availability.DownloadUrl))
                {
                    Process.Start(new ProcessStartInfo(_availability.DownloadUrl) { UseShellExecute = true });
                }
            }
            catch (Exception)
            {
                // 打不开浏览器也不要卡住用户；面板里的“打开下载页”还能再试一次。
            }

            Close();
        }
    }
}
