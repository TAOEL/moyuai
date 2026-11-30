using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    // T4-09/C：把“检查更新”从只有右键才看得到的隐藏菜单，搬到账号面板里。
    // 只做“发现新版本 + 引导下载”，绝不替换正在运行的程序——覆盖 Program Files
    // 下的插件需要提权，而运行中的 DLL 也无法被替换。
    internal sealed class MoyuUpdateSection : Border
    {
        private readonly TextBlock _resultBlock;
        private readonly Button _checkButton;
        private readonly Button _downloadButton;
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

            var version = new TextBlock
            {
                Text = "当前版本 " + ReadVersionText(),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            version.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(title);
            Grid.SetColumn(version, 1);
            header.Children.Add(version);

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
        }

        // 面板与菜单都要显示“当前版本”，统一读 Host 程序集版本（0.1.1.0 → 0.1.1）。
        internal static string ReadVersionText()
        {
            var version = typeof(MoyuUpdateSection).Assembly.GetName().Version;
            if (version == null) return "未知";
            return version.Major + "." + version.Minor + "." + Math.Max(version.Build, 0);
        }

        // 纯文本映射单独抽出来，便于单测覆盖，不依赖 WPF 实例。
        internal static string DescribeResult(ReleaseUpdateCheck result)
        {
            switch (result.Status)
            {
                case ReleaseUpdateStatus.UpToDate:
                    return "当前已是最新版本 " + result.LatestVersion + "。";
                case ReleaseUpdateStatus.Available:
                    return "发现新版本 " + result.LatestVersion + "（当前 " + result.CurrentVersion +
                           "）。点“打开下载页”获取安装包，安装前请先关闭 CorelDRAW。";
                case ReleaseUpdateStatus.Mandatory:
                    return "发现必须安装的新版本 " + result.LatestVersion + "（当前 " + result.CurrentVersion +
                           "）。请尽快下载安装。";
                case ReleaseUpdateStatus.Incompatible:
                    return string.IsNullOrWhiteSpace(result.Message)
                        ? "当前版本与发布通道不兼容，请联系我们获取适配版本。"
                        : result.Message;
                default:
                    return "未获取到版本信息。";
            }
        }

        internal static string? ResolveDownloadUrl(string baseUrl, string? downloadPath)
        {
            // net48 没有可空注解，这里先归一化成本地非空变量，避免空引用与编译告警。
            var path = downloadPath ?? string.Empty;
            if (path.Length == 0) return null;
            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
            if (!path.StartsWith("/", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(baseUrl))
            {
                return null;
            }
            return baseUrl.TrimEnd('/') + path;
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

        // 扁平安装的“真正安装根”是 %LOCALAPPDATA%\Moyu.Cdr（App 在这里），
        // 而面板 DLL 位于 Program Files 的 Addons 目录下，不能直接拿它的目录当根。
        internal static string ResolveInstallRoot()
        {
            // Host 内也有 Moyu.Cdr.Host.Environment 命名空间，必须写全名避免被遮蔽。
            var localRoot = Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "Moyu.Cdr");
            var settingsPath = Path.Combine(localRoot, "Config", "settings.json");
            if (File.Exists(settingsPath) || Directory.Exists(Path.Combine(localRoot, "App")))
            {
                return localRoot;
            }

            return ModuleLayout.ResolveInstallRootFromAssemblyPath(
                typeof(MoyuUpdateSection).Assembly.Location);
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
                var endpoint = CloudEndpointConfig.Resolve(installRoot);

                var rootTrust = ReleaseRootTrust.LoadDefault();
                if (rootTrust.Roots == null || rootTrust.Roots.Count == 0)
                {
                    // 没有内置根公钥时不准降级成“已是最新”，必须明确告知不可校验。
                    ShowResult("当前安装包没有内置更新信任根，无法联网检查更新。请到发布页重新下载最新安装包。");
                    return;
                }

                var version = ReadVersionText();
                var checker = new ReleaseUpdateChecker(
                    new ReleaseTrustStore(rootTrust),
                    new HttpReleaseFeedSource(
                        endpoint.BaseUrl,
                        15000,
                        IsLoopback(endpoint.BaseUrl)),
                    endpoint.ProductId,
                    ReleaseChannels.Trial);

                var result = await Task.Run(
                    () => checker.Check(DateTime.UtcNow, version, version)).ConfigureAwait(true);

                ShowResult(DescribeResult(result));

                if (result.Status == ReleaseUpdateStatus.Available ||
                    result.Status == ReleaseUpdateStatus.Mandatory)
                {
                    _downloadUrl = ResolveDownloadUrl(endpoint.BaseUrl, result.DownloadPath);
                    _downloadButton.Visibility = _downloadUrl == null ? Visibility.Collapsed : Visibility.Visible;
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

        private static bool IsLoopback(string baseUrl)
        {
            Uri uri;
            return Uri.TryCreate(baseUrl, UriKind.Absolute, out uri) && uri.IsLoopback;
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
