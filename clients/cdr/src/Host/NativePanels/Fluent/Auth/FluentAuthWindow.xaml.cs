using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Moyu.Cdr.Shared;
using Newtonsoft.Json.Linq;

namespace Moyu.Cdr.Host.NativePanels.Fluent.Auth
{
    // XAML 生成的 partial 是 public，code-behind 必须同级别，否则 CS0262。
    public enum AuthView
    {
        Login,
        Register,
        Reset
    }

    /// <summary>
    /// 登录 / 注册 / 找回密码三合一弹窗。
    /// 刻意不继承 NativeToolPanelBase：那套骨架是“侧栏功能页”（固定页头 + 滚动区 + 状态栏），
    /// 套在登录上会把表单挤成窄条；这里只要一个居中卡片，所以窗口自己排版。
    /// </summary>
    public partial class FluentAuthWindow : Wpf.Ui.Controls.FluentWindow
    {
        private AuthView _view = AuthView.Login;
        private bool _busy;

        public FluentAuthWindow()
        {
            InitializeComponent();
            // 回车提交是表单的基本预期；Esc 关闭，避免用户找右上角小叉。
            KeyDown += OnWindowKeyDown;
        }

        /// <summary>登录或注册成功后触发，调用方据此刷新账号面板。</summary>
        public event EventHandler? Authenticated;

        public void ShowView(AuthView view)
        {
            _view = view;
            HideNotice();

            LoginView.Visibility = view == AuthView.Login ? Visibility.Visible : Visibility.Collapsed;
            RegisterView.Visibility = view == AuthView.Register ? Visibility.Visible : Visibility.Collapsed;
            ResetView.Visibility = view == AuthView.Reset ? Visibility.Visible : Visibility.Collapsed;

            // 找回密码内部还有“申请 / 改密码”两步，每次进来都从第一步开始。
            ResetRequestPanel.Visibility = Visibility.Visible;
            ResetConfirmPanel.Visibility = Visibility.Collapsed;

            var style = (Style)FindResource("SegmentSelectedStyle");
            var normal = (Style)FindResource("SegmentStyle");
            SegmentLogin.Style = view == AuthView.Register ? normal : style;
            SegmentRegister.Style = view == AuthView.Register ? style : normal;

            switch (view)
            {
                case AuthView.Register:
                    Headline.Text = "创建账号";
                    Subline.Text = "注册成功后直接登录，权益会自动同步到这台电脑。";
                    FooterHint.Text = "注册即表示同意墨鱼 AI 的服务条款与隐私政策。";
                    RegisterName.Focus();
                    break;
                case AuthView.Reset:
                    Headline.Text = "找回密码";
                    Subline.Text = "用注册邮箱收一封重置信，不用联系客服。";
                    FooterHint.Text = "重置码 10 分钟内有效，过期可以重新发送。";
                    ResetEmail.Focus();
                    break;
                default:
                    Headline.Text = "欢迎回来";
                    Subline.Text = "登录后自动同步账号权益，不用再填激活码。";
                    FooterHint.Text = "账号与设备绑定，换电脑登录会自动登记新设备。";
                    LoginEmail.Focus();
                    break;
            }
        }

        private async void OnLoginClick(object sender, RoutedEventArgs e)
        {
            await LoginAsync();
        }

        private async void OnRegisterClick(object sender, RoutedEventArgs e)
        {
            await RegisterAsync();
        }

        private async void OnSendResetClick(object sender, RoutedEventArgs e)
        {
            await SendResetAsync();
        }

        private async void OnConfirmResetClick(object sender, RoutedEventArgs e)
        {
            await ConfirmResetAsync();
        }

        private void OnForgotClick(object sender, RoutedEventArgs e)
        {
            // 把刚在登录框里敲的邮箱带过去，少打一遍。
            var email = LoginEmail.Text.Trim();
            if (email.Length > 0)
            {
                ResetEmail.Text = email;
            }
            ShowView(AuthView.Reset);
        }

        private void OnBackToLoginClick(object sender, RoutedEventArgs e)
        {
            ShowView(AuthView.Login);
        }

        private void OnSegmentLoginClick(object sender, RoutedEventArgs e)
        {
            if (_view != AuthView.Login)
            {
                ShowView(AuthView.Login);
            }
        }

        private void OnSegmentRegisterClick(object sender, RoutedEventArgs e)
        {
            if (_view != AuthView.Register)
            {
                ShowView(AuthView.Register);
            }
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }

            if (e.Key != Key.Enter || _busy)
            {
                return;
            }

            // 密码框和文本框里回车都算“提交当前表单”，用户不用去点按钮。
            e.Handled = true;
            switch (_view)
            {
                case AuthView.Register:
                    _ = RegisterAsync();
                    break;
                case AuthView.Reset:
                    if (ResetConfirmPanel.Visibility == Visibility.Visible)
                    {
                        _ = ConfirmResetAsync();
                    }
                    else
                    {
                        _ = SendResetAsync();
                    }
                    break;
                default:
                    _ = LoginAsync();
                    break;
            }
        }

        private async Task LoginAsync()
        {
            if (_busy)
            {
                return;
            }

            var email = LoginEmail.Text.Trim();
            var password = LoginPassword.Password;
            if (!LooksLikeEmail(email))
            {
                ShowNotice("请填写正确的邮箱地址。", true);
                LoginEmail.Focus();
                return;
            }
            if (password.Length == 0)
            {
                ShowNotice("请填写密码。", true);
                LoginPassword.Focus();
                return;
            }

            var ok = await RunCommandAsync(
                Actions.CloudLogin,
                new JObject { ["email"] = email, ["password"] = password },
                "登录成功，正在同步账号权益。");
            if (ok)
            {
                Finish();
            }
        }

        private async Task RegisterAsync()
        {
            if (_busy)
            {
                return;
            }

            var displayName = RegisterName.Text.Trim();
            var email = RegisterEmail.Text.Trim();
            var password = RegisterPassword.Password;
            var confirm = RegisterConfirm.Password;

            if (displayName.Length == 0)
            {
                ShowNotice("请填写昵称。", true);
                RegisterName.Focus();
                return;
            }
            if (!LooksLikeEmail(email))
            {
                ShowNotice("请填写正确的邮箱地址。", true);
                RegisterEmail.Focus();
                return;
            }
            if (password.Length < 8)
            {
                ShowNotice("密码至少 8 位，太短容易被猜到。", true);
                RegisterPassword.Focus();
                return;
            }
            if (!string.Equals(password, confirm, StringComparison.Ordinal))
            {
                ShowNotice("两次输入的密码不一致。", true);
                RegisterConfirm.Focus();
                return;
            }

            var ok = await RunCommandAsync(
                Actions.CloudRegister,
                new JObject
                {
                    ["email"] = email,
                    ["password"] = password,
                    ["displayName"] = displayName
                },
                "注册成功，已自动登录。");
            if (ok)
            {
                Finish();
            }
        }

        private async Task SendResetAsync()
        {
            if (_busy)
            {
                return;
            }

            var email = ResetEmail.Text.Trim();
            if (!LooksLikeEmail(email))
            {
                ShowNotice("请填写正确的邮箱地址。", true);
                ResetEmail.Focus();
                return;
            }

            var ok = await RunCommandAsync(
                Actions.CloudPasswordResetRequest,
                new JObject { ["email"] = email },
                "如果这个邮箱已注册，重置码正在发送，请查收邮件。");
            if (!ok)
            {
                return;
            }

            // 服务端对未注册邮箱也回成功（防探测），所以这里不做“邮箱不存在”的判断，
            // 直接进第二步：用户手里有码就填，没有就重发或找客服。
            ResetRequestPanel.Visibility = Visibility.Collapsed;
            ResetConfirmPanel.Visibility = Visibility.Visible;
            ResetToken.Focus();
        }

        private async Task ConfirmResetAsync()
        {
            if (_busy)
            {
                return;
            }

            var token = ResetToken.Text.Trim();
            var password = ResetPassword.Password;
            if (token.Length == 0)
            {
                ShowNotice("请把邮件里的重置码粘进来。", true);
                ResetToken.Focus();
                return;
            }
            if (password.Length < 8)
            {
                ShowNotice("新密码至少 8 位。", true);
                ResetPassword.Focus();
                return;
            }

            var ok = await RunCommandAsync(
                Actions.CloudPasswordResetConfirm,
                new JObject { ["token"] = token, ["newPassword"] = password },
                "密码已更新，用新密码登录即可。");
            if (!ok)
            {
                return;
            }

            // 改完直接回登录页，并把邮箱带过去，省得用户再敲一次。
            LoginEmail.Text = ResetEmail.Text.Trim();
            LoginPassword.Password = string.Empty;
            ShowView(AuthView.Login);
            ShowNotice("密码已更新，用新密码登录即可。", false);
        }

        private async Task<bool> RunCommandAsync(string action, JObject payload, string successText)
        {
            SetBusy(true);
            HideNotice();
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(action, payload, CancellationToken.None);
                if (!response.Success)
                {
                    // 命令层已经把服务端错误翻成中文，这里直接展示，不再二次包装。
                    var message = string.IsNullOrWhiteSpace(response.Message)
                        ? "操作失败，请稍后重试。"
                        : response.Message;
                    ShowNotice(message, true);
                    AuthLog.Log(action + " failed: " + response.ErrorCode + " " + message);
                    return false;
                }

                AuthLog.Log(action + " ok");
                if (action == Actions.CloudPasswordResetRequest)
                {
                    ShowNotice(successText, false);
                }
                else if (action != Actions.CloudPasswordResetConfirm)
                {
                    ShowNotice(successText, false);
                }
                return true;
            }
            catch (Exception exception)
            {
                AuthLog.Log(action + " exception: " + exception);
                ShowNotice("操作失败，请检查网络后重试。", true);
                return false;
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void Finish()
        {
            try
            {
                Authenticated?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                // 刷新面板失败不该把已经成功的登录变成“看起来没反应”。
                AuthLog.Log("authenticated handler failed: " + exception);
            }
            Close();
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            LoginButton.IsEnabled = !busy;
            RegisterButton.IsEnabled = !busy;
            SendResetButton.IsEnabled = !busy;
            ConfirmResetButton.IsEnabled = !busy;
            SegmentLogin.IsEnabled = !busy;
            SegmentRegister.IsEnabled = !busy;
            Cursor = busy ? Cursors.Wait : Cursors.Arrow;
        }

        private void ShowNotice(string message, bool isError)
        {
            Notice.Severity = isError
                ? Wpf.Ui.Controls.InfoBarSeverity.Error
                : Wpf.Ui.Controls.InfoBarSeverity.Success;
            Notice.Message = message;
            Notice.IsOpen = true;
        }

        private void HideNotice()
        {
            Notice.IsOpen = false;
        }

        private static bool LooksLikeEmail(string value)
        {
            var text = value == null ? string.Empty : value.Trim();
            var at = text.IndexOf('@');
            return at > 0 && at < text.Length - 1 && text.IndexOf('.', at) > at + 1;
        }
    }
}
