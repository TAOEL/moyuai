using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Host.NativePanels.Components;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    // 原生账号面板：登录、激活、刷新、退出全部走 cloud.* Bridge 命令，
    // 不在 UI 层直接访问 HTTP 或本地凭证文件。
    internal sealed class AccountPanel : NativeToolPanelBase, INativeToolResettablePanel, INativeToolStatusPanel
    {
        private readonly TextBlock _statusTitle;
        private readonly TextBlock _statusDetail;
        private readonly StackPanel _loginSection;
        private readonly StackPanel _activationSection;
        private readonly StackPanel _moduleSection;
        private readonly StackPanel _moduleRows;
        private readonly StackPanel _planRows;
        private readonly TextBox _emailBox;
        private readonly PasswordBox _passwordBox;
        private readonly TextBox _activationBox;
        private readonly TextBlock _messageBlock;
        private readonly Button _loginButton;
        private readonly Button _activateButton;
        private readonly Button _refreshButton;
        private readonly Button _logoutButton;
        private readonly Button _redeemToggleButton;

        private bool _busy;
        private bool _loadedOnce;
        private bool _loggedIn;
        private bool _deviceRegistered;
        private bool _licenseActive;
        private bool _showActivation;
        private string? _email;
        private string? _deviceId;
        private string? _licenseId;
        private string? _licenseExpiresAt;
        // 云端最近一次同步失败的错误码（来自 cloud.status 的 lastError），null 表示没失败。
        private string? _lastErrorCode;
        private JArray? _modules;

        public AccountPanel()
        {
            _statusTitle = CreateStatusTitle();
            _statusDetail = CreateStatusDetail();
            _emailBox = CreateTextBox("");
            _passwordBox = CreatePasswordBox();
            _activationBox = CreateTextBox("");
            _messageBlock = new TextBlock
            {
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 8),
                Visibility = Visibility.Collapsed
            };
            _messageBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");

            _moduleRows = new StackPanel();
            _planRows = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
            _moduleSection = CreateModulesSection();

            _loginButton = CreateButton("登录", true);
            _activateButton = CreateButton("兑换", true);
            _refreshButton = CreateButton("刷新状态", false);
            _logoutButton = CreateButton("退出登录", false);
            _redeemToggleButton = CreateButton("使用兑换码", false);

            _loginButton.Click += async (sender, args) => await LoginAsync();
            _activateButton.Click += async (sender, args) => await ActivateAsync();
            _refreshButton.Click += async (sender, args) => await RefreshStatusAsync(true);
            _logoutButton.Click += async (sender, args) => await LogoutAsync();
            _redeemToggleButton.Click += (sender, args) =>
            {
                _showActivation = !_showActivation;
                ApplySections();
            };

            var root = CreateRoot("登录后自动同步账号权益；未订阅的模块会显示出来，但需要开通后才能执行。");
            root.Children.Add(CreateDescription("登录后自动同步账号权益；未订阅的模块会显示出来，但需要开通后才能执行。"));
            root.Children.Add(CreateStatusCard());
            root.Children.Add(_moduleSection);
            _loginSection = CreateLoginSection();
            _activationSection = CreateActivationSection();
            root.Children.Add(_loginSection);
            root.Children.Add(_activationSection);
            root.Children.Add(_messageBlock);
            root.Children.Add(CreateLogoutRow());
            // 版本与检查更新放在账号面板底部：用户打开 Dock 就能看到，
            // 不需要像以前那样去右键工具栏小图标才发现入口。
            root.Children.Add(new MoyuUpdateSection());

            // 账号面板内容会随模块/套餐数量增长，必须能纵向滚动；
            // 否则套餐列表会被窗口底部裁掉，用户看得到提示却点不到“创建订单”。
            var scrollHost = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false
            };
            scrollHost.SetResourceReference(StyleProperty, "MoyuOverlayScrollViewer");
            scrollHost.Content = root;
            Content = scrollHost;

            ApplySections();
            Loaded += OnLoaded;
        }

        public event Action<string, NativeToolStatusKind>? StatusRequested;

        public void ResetSettings()
        {
            _emailBox.Text = string.Empty;
            _passwordBox.Password = string.Empty;
            _activationBox.Text = string.Empty;
            ShowMessage(string.Empty, false);
            PublishStatus("账号表单已重置", NativeToolStatusKind.Neutral);
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_loadedOnce)
            {
                return;
            }

            _loadedOnce = true;
            await RefreshStatusAsync(false);
        }

        private Border CreateStatusCard()
        {
            var card = new Border
            {
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            card.SetResourceReference(StyleProperty, "MoyuPanelCard");

            var stack = new StackPanel();
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(_statusTitle);

            _refreshButton.Height = 24;
            _refreshButton.MinWidth = 68;
            _refreshButton.Padding = new Thickness(8, 0, 8, 0);
            _refreshButton.FontSize = 11;
            _refreshButton.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(_refreshButton, 1);
            header.Children.Add(_refreshButton);
            stack.Children.Add(header);
            stack.Children.Add(_statusDetail);
            card.Child = stack;
            return card;
        }

        private StackPanel CreateLoginSection()
        {
            var section = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            section.Children.Add(CreateField("邮箱", _emailBox));
            section.Children.Add(CreateField("密码", _passwordBox));
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 6)
            };
            actions.Children.Add(_loginButton);
            section.Children.Add(actions);
            return section;
        }

        private StackPanel CreateActivationSection()
        {
            var section = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            section.Children.Add(CreateNotice("已有兑换码可在这里使用；正常登录不需要激活码。"));
            section.Children.Add(CreateField("兑换码", _activationBox));
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 6)
            };
            actions.Children.Add(_activateButton);
            section.Children.Add(actions);
            return section;
        }

        private StackPanel CreateModulesSection()
        {
            var section = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var card = new Border
            {
                Padding = new Thickness(14, 12, 14, 12)
            };
            card.SetResourceReference(StyleProperty, "MoyuPanelCard");
            var stack = new StackPanel();
            var title = new TextBlock
            {
                Text = "功能模块",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            stack.Children.Add(title);
            var hint = new TextBlock
            {
                Text = "免费模块登录即用；未订阅模块仍然可见，开通后无需重启插件。",
                FontSize = 11,
                LineHeight = 17,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 8)
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            stack.Children.Add(hint);
            stack.Children.Add(_moduleRows);
            stack.Children.Add(_planRows);
            card.Child = stack;
            section.Children.Add(card);
            return section;
        }

        private StackPanel CreateLogoutRow()
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 8, 0, 0)
            };
            _logoutButton.Width = 120;
            _redeemToggleButton.Width = 112;
            _redeemToggleButton.Height = 30;
            _redeemToggleButton.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(_logoutButton);
            row.Children.Add(_redeemToggleButton);
            return row;
        }

        private static TextBlock CreateStatusTitle()
        {
            var title = new TextBlock
            {
                Text = "未登录",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return title;
        }

        private static TextBlock CreateStatusDetail()
        {
            var detail = new TextBlock
            {
                Text = "还没有登录。登录并激活后，全部工具才会放行。",
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            return detail;
        }

        private static Button CreateButton(string text, bool primary)
        {
            var button = new Button
            {
                Content = text,
                Height = 30,
                MinWidth = 88,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12
            };
            button.SetResourceReference(StyleProperty, primary ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
            return button;
        }

        private static PasswordBox CreatePasswordBox()
        {
            var box = new PasswordBox();
            box.SetResourceReference(StyleProperty, "MoyuPasswordBox");
            return box;
        }

        private async Task RefreshStatusAsync(bool userInitiated)
        {
            if (_busy)
            {
                return;
            }

            SetBusy(true);
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.CloudStatus,
                    new JObject(),
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    ShowResponseError(response);
                    return;
                }

                ApplyStatus(response.Payload);
                if (userInitiated && !string.IsNullOrWhiteSpace(_lastErrorCode))
                {
                    // 刷新按钮点了必须有结果：要么权益同步成功，要么把原因说清楚。
                    ShowMessage("同步失败：" + DescribeSyncFailure(_lastErrorCode!), true);
                }
                else if (userInitiated)
                {
                    ShowMessage("状态已刷新。", false);
                }

                PublishStatus(
                    _licenseActive
                        ? "账号权益已同步 · 可以开始使用"
                        : _loggedIn && !string.IsNullOrWhiteSpace(_lastErrorCode)
                            ? "账号同步失败 · " + DescribeSyncFailure(_lastErrorCode!)
                            : _loggedIn ? "已登录 · 正在同步账号权益" : "未登录 · 请先登录",
                    _licenseActive
                        ? NativeToolStatusKind.Success
                        : _loggedIn && !string.IsNullOrWhiteSpace(_lastErrorCode)
                            ? NativeToolStatusKind.Error
                            : NativeToolStatusKind.Neutral);
            }
            catch (Exception exception)
            {
                ShowMessage("读取账号状态失败，请稍后重试。", true);
                PublishStatus("账号状态读取失败", NativeToolStatusKind.Error);
                System.Diagnostics.Debug.WriteLine(exception);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task LoginAsync()
        {
            if (_busy)
            {
                return;
            }

            var email = _emailBox.Text.Trim();
            var password = _passwordBox.Password;
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ShowMessage("请先填写邮箱和密码。", true);
                return;
            }

            await ExecuteAccountCommandAsync(
                Actions.CloudLogin,
                new JObject
                {
                    ["email"] = email,
                    ["password"] = password
                },
                "登录成功。",
                clearPassword: true);
        }

        private async Task ActivateAsync()
        {
            if (_busy)
            {
                return;
            }

            var activationCode = _activationBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(activationCode))
            {
                ShowMessage("请先填写激活码。", true);
                return;
            }

            await ExecuteAccountCommandAsync(
                Actions.CloudActivate,
                new JObject { ["activationCode"] = activationCode },
                "兑换成功。工具已经可以使用。",
                clearActivationCode: true);
        }

        private async Task LogoutAsync()
        {
            if (_busy)
            {
                return;
            }

            await ExecuteAccountCommandAsync(
                Actions.CloudLogout,
                new JObject(),
                "已退出账号，本机凭证已清除。");
        }

        private async Task ExecuteAccountCommandAsync(
            string action,
            JObject payload,
            string successMessage,
            bool clearPassword = false,
            bool clearActivationCode = false)
        {
            SetBusy(true);
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    action,
                    payload,
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    ShowResponseError(response);
                    PublishStatus(response.Message ?? "账号操作失败", NativeToolStatusKind.Error);
                    return;
                }

                if (clearPassword)
                {
                    _passwordBox.Password = string.Empty;
                }

                if (clearActivationCode)
                {
                    _activationBox.Text = string.Empty;
                }

                ApplyStatus(response.Payload);
                ShowMessage(successMessage, false);
                PublishStatus(successMessage, NativeToolStatusKind.Success);
            }
            catch (Exception exception)
            {
                ShowMessage("账号操作失败，请检查网络后重试。", true);
                PublishStatus("账号操作失败", NativeToolStatusKind.Error);
                System.Diagnostics.Debug.WriteLine(exception);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ApplyStatus(JObject? payload)
        {
            if (payload == null)
            {
                ShowMessage("云授权返回了空状态，请重试。", true);
                return;
            }

            _loggedIn = payload.Value<bool?>("loggedIn") ?? false;
            _deviceRegistered = payload.Value<bool?>("deviceRegistered") ?? false;
            _licenseActive = payload.Value<bool?>("licenseActive") ?? false;
            _email = payload.Value<string>("email");
            _deviceId = payload.Value<string>("deviceId");
            _licenseId = payload.Value<string>("licenseId");
            _licenseExpiresAt = payload.Value<string>("licenseExpiresAt");
            // 为什么要把 lastError 也读出来：cloud.status 刷新失败时命令本身仍然“成功”，
            // 只把原因放在这个字段里。以前面板不看它，于是一直显示“正在同步账号权益”，
            // 用户只能反复点刷新、以为插件连不上服务。
            _lastErrorCode = payload.Value<string>("lastError");

            // 即使服务端说 licenseActive，也必须确认三项宿主权益都在；
            // 这样面板不会在策略被后台收窄时误报“可以用”。
            var entitlements = payload["entitlements"] as JArray;
            _licenseActive = _licenseActive && HasHostBinding(entitlements);

            _modules = payload["modules"] as JArray;
            if (!string.IsNullOrWhiteSpace(_email))
            {
                _emailBox.Text = _email!;
            }

            RenderModules();
            ApplySections();
        }

        private void ApplySections()
        {
            _loginSection.Visibility = _loggedIn ? Visibility.Collapsed : Visibility.Visible;
            _activationSection.Visibility = _loggedIn && _showActivation ? Visibility.Visible : Visibility.Collapsed;
            _logoutButton.Visibility = _loggedIn ? Visibility.Visible : Visibility.Collapsed;
            _redeemToggleButton.Visibility = _loggedIn ? Visibility.Visible : Visibility.Collapsed;
            _moduleSection.Visibility = _loggedIn ? Visibility.Visible : Visibility.Collapsed;

            if (_licenseActive)
            {
                _statusTitle.Text = "账号已同步";
                _statusTitle.SetResourceReference(TextBlock.ForegroundProperty, "MoyuStatusSuccessText");
            }
            else if (_loggedIn && !string.IsNullOrWhiteSpace(_lastErrorCode))
            {
                // 有明确失败原因时不能再显示“正在同步”，否则用户永远等不到结果。
                _statusTitle.Text = "账号同步失败";
                _statusTitle.SetResourceReference(TextBlock.ForegroundProperty, "MoyuStatusErrorText");
            }
            else if (_loggedIn)
            {
                _statusTitle.Text = "正在同步账号权益";
                _statusTitle.SetResourceReference(TextBlock.ForegroundProperty, "MoyuStatusBusyText");
            }
            else
            {
                _statusTitle.Text = "未登录";
                _statusTitle.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            }

            _statusDetail.Text = BuildStatusDetail();
        }

        private string BuildStatusDetail()
        {
            if (!_loggedIn)
            {
                return "还没有登录。登录后会自动同步账号权益，不需要再输入激活码。";
            }

            var parts = new List<string>
            {
                string.IsNullOrWhiteSpace(_email) ? "已登录" : _email!
            };
            if (!string.IsNullOrWhiteSpace(_deviceId))
            {
                parts.Add("设备 " + Shorten(_deviceId!));
            }

            if (_licenseActive)
            {
                parts.Add("账号权益已同步");
                if (!string.IsNullOrWhiteSpace(_licenseExpiresAt))
                {
                    parts.Add("到期 " + FormatDate(_licenseExpiresAt!));
                }
                if (!string.IsNullOrWhiteSpace(_licenseId))
                {
                    parts.Add("授权 " + Shorten(_licenseId!));
                }
            }
            else if (!_deviceRegistered)
            {
                parts.Add("设备正在注册");
            }
            else if (!string.IsNullOrWhiteSpace(_lastErrorCode))
            {
                parts.Add("同步失败：" + DescribeSyncFailure(_lastErrorCode));
            }
            else
            {
                parts.Add("正在同步账号权益；如果一直停在这里，点“刷新状态”");
            }

            return string.Join(" · ", parts);
        }

        // 把云端错误码翻成用户能执行的动作，避免把“登录态失效”说成“检查网络”。
        private static string DescribeSyncFailure(string code)
        {
            switch ((code ?? string.Empty).ToUpperInvariant())
            {
                case "SESSION_REUSE_DETECTED":
                case "CREDENTIAL_REPLAY_REJECTED":
                case "TOKEN_REVOKED":
                case "TOKEN_EXPIRED":
                case "UNAUTHORIZED":
                    return "登录状态已失效，请退出登录后重新登录。";
                case "DEVICE_REVOKED":
                    return "这台设备已被解绑，请重新登录。";
                case "DEVICE_NOT_REGISTERED":
                    return "设备未注册，请重新登录。";
                case "LICENSE_REVOKED":
                    return "授权已被撤销，请联系客服。";
                case "LICENSE_EXPIRED":
                    return "授权已过期，请续费。";
                case "LICENSE_INACTIVE":
                case "LICENSE_NOT_FOUND":
                    return "账号授权还没同步完成，请重新登录后再刷新。";
                case "CLOUD_UNAVAILABLE":
                    return "连不上本地授权服务（127.0.0.1:3000），请确认服务已启动。";
                default:
                    return "云端校验失败（" + code + "），请稍后重试。";
            }
        }

        private static bool HasHostBinding(JArray? entitlements)
        {
            if (entitlements == null)
            {
                return false;
            }

            var granted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in entitlements.OfType<JObject>())
            {
                if (item.Value<bool?>("value") == true)
                {
                    var key = item.Value<string>("key");
                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        granted.Add(key!);
                    }
                }
            }

            return granted.Contains("core.app")
                && granted.Contains("host.bridge")
                && granted.Contains("host.cdr");
        }

        private static string Shorten(string value)
        {
            if (value.Length <= 14)
            {
                return value;
            }

            return value.Substring(0, 8) + "…" + value.Substring(value.Length - 4);
        }

        private static string FormatDate(string value)
        {
            if (value.Length >= 10)
            {
                return value.Substring(0, 10);
            }

            return value;
        }

        private void RenderModules()
        {
            _moduleRows.Children.Clear();
            var modules = _modules == null
                ? new List<JObject>()
                : _modules.OfType<JObject>().ToList();
            if (modules.Count == 0)
            {
                var empty = new TextBlock
                {
                    Text = "登录后会自动同步模块状态。",
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 4)
                };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
                _moduleRows.Children.Add(empty);
                return;
            }

            foreach (var module in modules)
            {
                _moduleRows.Children.Add(CreateModuleRow(module));
            }
        }

        private Border CreateModuleRow(JObject module)
        {
            var key = module.Value<string>("key") ?? string.Empty;
            var name = module.Value<string>("name") ?? key;
            var description = module.Value<string>("description") ?? string.Empty;
            var state = module.Value<string>("state") ?? "locked";
            var canExecute = module.Value<bool?>("canExecute") ?? false;
            var validTo = module.Value<string>("validTo");

            var row = new Border
            {
                Padding = new Thickness(0, 6, 0, 6),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            row.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderStrong");
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel();
            var title = new TextBlock
            {
                Text = name,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            textStack.Children.Add(title);
            if (!string.IsNullOrWhiteSpace(description))
            {
                var detail = new TextBlock
                {
                    Text = description,
                    FontSize = 10,
                    LineHeight = 15,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                detail.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
                textStack.Children.Add(detail);
            }
            Grid.SetColumn(textStack, 0);
            grid.Children.Add(textStack);

            var stateText = new TextBlock
            {
                Text = ModuleStateText(state) +
                       (string.IsNullOrWhiteSpace(validTo) ? string.Empty : " · " + FormatDate(validTo!)),
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0)
            };
            stateText.SetResourceReference(
                TextBlock.ForegroundProperty,
                canExecute ? "MoyuStatusSuccessText" : "MoyuStatusBusyText");
            Grid.SetColumn(stateText, 1);
            grid.Children.Add(stateText);

            if (!canExecute)
            {
                var subscribe = CreateButton("订阅", false);
                subscribe.Height = 26;
                subscribe.MinWidth = 58;
                subscribe.FontSize = 11;
                subscribe.Margin = new Thickness(0);
                subscribe.Click += async (sender, args) => await ShowPlansAsync(key);
                Grid.SetColumn(subscribe, 2);
                grid.Children.Add(subscribe);
            }

            row.Child = grid;
            return row;
        }

        private static string ModuleStateText(string state)
        {
            switch (state)
            {
                case "free":
                    return "免费可用";
                case "trial":
                    return "试用中";
                case "subscribed":
                    return "已订阅";
                case "expired":
                    return "已到期";
                default:
                    return "未订阅";
            }
        }

        private async Task ShowPlansAsync(string moduleKey)
        {
            if (_busy)
            {
                return;
            }
            SetBusy(true);
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.CloudPlans,
                    new JObject(),
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    ShowResponseError(response);
                    return;
                }
                RenderPlans(response.Payload?["plans"] as JArray, moduleKey);
                ShowMessage("选择套餐后点“创建订单”。当前没有在线支付，订单会进入后台待确认。", false);
            }
            catch (Exception exception)
            {
                ShowMessage("套餐列表读取失败，请稍后重试。", true);
                System.Diagnostics.Debug.WriteLine(exception);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void RenderPlans(JArray? plans, string moduleKey)
        {
            _planRows.Children.Clear();
            _planRows.Visibility = Visibility.Visible;
            if (plans == null)
            {
                return;
            }
            foreach (var plan in plans.OfType<JObject>())
            {
                // CloudPlanInfo 序列化出来的字段是 moduleKeys（字符串数组），
                // 不是 modules（对象数组）；两种都兼容，避免套餐被过滤成空列表。
                var moduleKeys = plan["moduleKeys"] as JArray ?? plan["modules"] as JArray;
                var includesModule = moduleKeys != null &&
                    moduleKeys.Any(item =>
                    {
                        var value = item as JValue;
                        if (value != null)
                        {
                            return string.Equals(
                                value.Value<string>(),
                                moduleKey,
                                StringComparison.Ordinal);
                        }

                        var obj = item as JObject;
                        return obj != null && string.Equals(
                            obj.Value<string>("key"),
                            moduleKey,
                            StringComparison.Ordinal);
                    });
                if (!includesModule)
                {
                    continue;
                }
                var planId = plan.Value<string>("id") ?? string.Empty;
                var name = plan.Value<string>("name") ?? planId;
                var priceCents = plan.Value<int?>("priceCents") ?? 0;
                var row = new Border
                {
                    Padding = new Thickness(0, 4, 0, 4)
                };
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel();
                var label = new TextBlock
                {
                    Text = name + (priceCents == 0 ? " · 0 元（后台确认）" : " · ¥" + (priceCents / 100.0).ToString("0.00")),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
                info.Children.Add(label);
                var detail = new TextBlock
                {
                    Text = plan.Value<string>("description") ?? string.Empty,
                    FontSize = 10,
                    TextWrapping = TextWrapping.Wrap
                };
                detail.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
                info.Children.Add(detail);
                Grid.SetColumn(info, 0);
                grid.Children.Add(info);

                var order = CreateButton("创建订单", false);
                order.Height = 26;
                order.MinWidth = 70;
                order.FontSize = 11;
                order.Margin = new Thickness(8, 0, 0, 0);
                order.Click += async (sender, args) => await CreateOrderAsync(planId);
                Grid.SetColumn(order, 1);
                grid.Children.Add(order);
                row.Child = grid;
                _planRows.Children.Add(row);
            }
        }

        private async Task CreateOrderAsync(string planId)
        {
            if (_busy || string.IsNullOrWhiteSpace(planId))
            {
                return;
            }
            SetBusy(true);
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.CloudOrder,
                    new JObject { ["planId"] = planId },
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    ShowResponseError(response);
                    return;
                }
                var order = response.Payload?["order"] as JObject;
                var orderId = order?.Value<string>("orderId") ?? "订单";
                ShowMessage("订单已创建（" + Shorten(orderId) + "），请在后台确认后刷新状态。", false);
                PublishStatus("订单已创建，等待后台确认", NativeToolStatusKind.Neutral);
            }
            catch (Exception exception)
            {
                ShowMessage("创建订单失败，请稍后重试。", true);
                System.Diagnostics.Debug.WriteLine(exception);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ShowResponseError(ResponseDto response)
        {
            var message = response.Message;
            if (string.IsNullOrWhiteSpace(message))
            {
                message = RuntimeStateMapper.GetFriendlyErrorMessage(response.ErrorCode);
            }

            ShowMessage(message!, true);
        }

        private void ShowMessage(string message, bool isError)
        {
            _messageBlock.Text = message;
            _messageBlock.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
            _messageBlock.SetResourceReference(
                TextBlock.ForegroundProperty,
                isError ? "MoyuStatusErrorText" : "MoyuStatusSuccessText");
        }

        private void SetBusy(bool isBusy)
        {
            _busy = isBusy;
            _loginButton.IsEnabled = !isBusy;
            _activateButton.IsEnabled = !isBusy;
            _refreshButton.IsEnabled = !isBusy;
            _logoutButton.IsEnabled = !isBusy;
            _redeemToggleButton.IsEnabled = !isBusy;
            _emailBox.IsEnabled = !isBusy;
            _passwordBox.IsEnabled = !isBusy;
            _activationBox.IsEnabled = !isBusy;
        }

        private void PublishStatus(string message, NativeToolStatusKind kind)
        {
            StatusRequested?.Invoke(message, kind);
        }
    }
}
