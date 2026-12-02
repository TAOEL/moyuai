using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Releases;
using Moyu.Cdr.Host.Updates;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    // T4-09/C：把“检查更新”从只有右键才看得到的隐藏菜单，搬到账号面板里。
    // T4-09/A：同时订阅后台轮询结果——发现有新版就在这里挂一个绿色小标，
    // 用户不用点任何按钮，打开面板就知道。
    // 只做“发现新版本 + 引导下载”，绝不替换正在运行的程序：覆盖 Program Files
    // 下的插件需要提权，而运行中的 DLL 也无法被替换。
    internal sealed class MoyuUpdateSection : Border
    {
        private readonly TextBlock _resultBlock;
        private readonly Button _checkButton;
        private readonly Button _downloadButton;
        private readonly Border _badge;
        private readonly TextBlock _badgeText;
        private string? _downloadUrl;
        private bool _busy;

        public MoyuUpdateSection()
        {
            Padding = new Thickness(14, 12, 14, 12);
            Margin = new Thickness(0, 12, 0, 0);
            SetResourceReference(StyleProperty, "MoyuPanelCard");

            var title = new TextBlock
            {
                Text = "关于 Moyu.Cdr",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");

            _badgeText = new TextBlock
            {
                Text = "有新版本",
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center
            };
            _badgeText.Foreground = Brushes.White;

            _badge = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0xB3, 0x6A)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = _badgeText
            };

            var version = new TextBlock
            {
                Text = "当前版本 " + ReadVersionText(),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            version.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");

            var rightSide = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            rightSide.Children.Add(_badge);
            rightSide.Children.Add(version);

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(title);
            Grid.SetColumn(rightSide, 1);
            header.Children.Add(rightSide);

            var hint = new TextBlock
            {
                Text = "检查更新会读取云端已签名的发布记录，只提示新版本并打开下载页，不会在你工作时替换程序。",
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");

            _checkButton = CreateActionButton("检查更新", true);
            _checkButton.Click += async (sender, args) => await CheckAsync();

            _downloadButton = CreateActionButton("打开下载页", false);
            _downloadButton.Visibility = Visibility.Collapsed;
            _downloadButton.Click += (sender, args) => OpenDownloadPage();

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 10, 0, 0)
            };
            actions.Children.Add(_checkButton);
            actions.Children.Add(_downloadButton);

            _resultBlock = new TextBlock
            {
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _resultBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");

            var stack = new StackPanel();
            stack.Children.Add(header);
            stack.Children.Add(hint);
            stack.Children.Add(actions);
            stack.Children.Add(_resultBlock);
            Child = stack;

            // 后台轮询可能已经先跑完了，面板后建时要把已知结果补上，不然红点会“消失”。
            MoyuUpdateWatcher.Current.AvailabilityChanged += OnAvailabilityChanged;
            Unloaded += OnUnloaded;
            var known = MoyuUpdateWatcher.Current.Latest;
            if (known != null) ApplyAvailability(known);
        }

        // 面板与菜单都要显示“当前版本”，统一读 Host 程序集版本（0.1.2.0 → 0.1.2）。
        internal static string ReadVersionText()
        {
            return MoyuUpdateContext.ReadCurrentVersion();
        }

        // 纯文本映射单独抽出来，便于单测覆盖，不依赖 WPF 实例。
        internal static string DescribeResult(ReleaseUpdateCheck result)
        {
            var external = IsExternalDownload(result.DownloadPath);
            switch (result.Status)
            {
                case ReleaseUpdateStatus.UpToDate:
                    return "当前已是最新版本 " + result.LatestVersion + "。";
                case ReleaseUpdateStatus.Available:
                    return external
                        ? "发现新版本 " + result.LatestVersion + "（当前 " + result.CurrentVersion +
                          "，网盘下载）。点“打开下载页”到网盘获取安装包，下载后按提示安装。"
                        : "发现新版本 " + result.LatestVersion + "（当前 " + result.CurrentVersion +
                          "）。点“打开下载页”获取安装包，安装前请先关闭 CorelDRAW。";
                case ReleaseUpdateStatus.Mandatory:
                    return external
                        ? "发现必须安装的新版本 " + result.LatestVersion + "（当前 " + result.CurrentVersion +
                          "，网盘下载）。请尽快到网盘下载并安装。"
                        : "发现必须安装的新版本 " + result.LatestVersion + "（当前 " + result.CurrentVersion +
                          "）。请尽快下载安装。";
                case ReleaseUpdateStatus.Incompatible:
                    return string.IsNullOrWhiteSpace(result.Message)
                        ? "当前版本与发布通道不兼容，请联系我们获取适配版本。"
                        : result.Message;
                default:
                    return "未获取到版本信息。";
            }
        }

        // 外链发布（网盘）的下载地址是 https，本地自托管 / S3 / OSS 是站内路径。
        internal static bool IsExternalDownload(string? downloadPath)
        {
            return !string.IsNullOrEmpty(downloadPath) &&
                   downloadPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        internal static string? ResolveDownloadUrl(string baseUrl, string? downloadPath)
        {
            return MoyuUpdateContext.ResolveDownloadUrl(baseUrl, downloadPath);
        }

        // 扁平安装的“真正安装根”是 %LOCALAPPDATA%\Moyu.Cdr（App 在这里），
        // 而面板 DLL 位于 Program Files 的 Addons 目录下，不能直接拿它的目录当根。
        internal static string ResolveInstallRoot()
        {
            return MoyuUpdateContext.ResolveInstallRoot();
        }

        private static Button CreateActionButton(string text, bool primary)
        {
            var button = new Button
            {
                Content = text,
                Height = 30,
                MinWidth = 96,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12
            };
            button.SetResourceReference(StyleProperty, primary ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
            return button;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // 面板可能被反复创建（每次打开账号面板都是新实例），必须解绑静态事件，否则越挂越多。
            MoyuUpdateWatcher.Current.AvailabilityChanged -= OnAvailabilityChanged;
        }

        private void OnAvailabilityChanged(object sender, MoyuUpdateAvailability availability)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => ApplyAvailability(availability)));
                return;
            }

            ApplyAvailability(availability);
        }

        private void ApplyAvailability(MoyuUpdateAvailability availability)
        {
            _badgeText.Text = "有新版本 " + availability.LatestVersion;
            _badge.Visibility = Visibility.Visible;

            var external = IsExternalDownload(availability.DownloadUrl);
            if (!string.IsNullOrWhiteSpace(availability.DownloadUrl))
            {
                _downloadUrl = availability.DownloadUrl;
                _downloadButton.Content = external ? "打开网盘下载" : "打开下载页";
                _downloadButton.Visibility = Visibility.Visible;
            }

            ShowResult("后台检测到新版本 " + availability.LatestVersion + "（当前 " + availability.CurrentVersion +
                       (external
                           ? "，网盘下载）。点“打开网盘下载”获取安装包，下载后手动安装。"
                           : "）。点“打开下载页”获取安装包，安装前请先关闭 CorelDRAW。"));
        }

        private async Task CheckAsync()
        {
            if (_busy) return;
            _busy = true;
            _checkButton.IsEnabled = false;
            _downloadUrl = null;
            _downloadButton.Visibility = Visibility.Collapsed;
            ShowResult("正在检查更新…");

            try
            {
                var installRoot = ResolveInstallRoot();
                var rootTrust = ReleaseRootTrust.LoadDefault();
                if (rootTrust.Roots == null || rootTrust.Roots.Count == 0)
                {
                    // 没有内置根公钥时不准降级成“已是最新”，必须明确告知不可校验。
                    ShowResult("当前安装包没有内置更新信任根，无法联网检查更新。请到发布页重新下载最新安装包。");
                    return;
                }

                string baseUrl;
                var checker = MoyuUpdateContext.CreateChecker(installRoot, out baseUrl);
                var version = ReadVersionText();
                var result = await Task.Run(
                    () => checker.Check(TrustedClock.UtcNow, version, version)).ConfigureAwait(true);

                ShowResult(DescribeResult(result));

                if (result.Status == ReleaseUpdateStatus.Available ||
                    result.Status == ReleaseUpdateStatus.Mandatory)
                {
                    _downloadUrl = MoyuUpdateContext.ResolveDownloadUrl(baseUrl, result.DownloadPath);
                    _downloadButton.Visibility = _downloadUrl == null ? Visibility.Collapsed : Visibility.Visible;
                    _badgeText.Text = "有新版本 " + result.LatestVersion;
                    _badge.Visibility = Visibility.Visible;
                }
                else
                {
                    _badge.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception exception)
            {
                // 检查失败不能显示成“已是最新”，否则用户会错过安全更新。
                ShowResult("检查更新失败：" + exception.Message);
            }
            finally
            {
                _busy = false;
                _checkButton.IsEnabled = true;
            }
        }

        private void OpenDownloadPage()
        {
            var url = _downloadUrl;
            if (string.IsNullOrWhiteSpace(url)) return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception exception)
            {
                ShowResult("打开下载页失败：" + exception.Message + "，可复制链接手动打开：" + url);
            }
        }

        private void ShowResult(string text)
        {
            _resultBlock.Text = text;
            _resultBlock.Visibility = Visibility.Visible;
        }
    }
}
