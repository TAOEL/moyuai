using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Moyu.Cdr.Tests
{
    // M3-4 原生账号面板的源码契约：面板、入口、拦截按钮与日志脱敏必须同时存在，
    // 防止后续改界面时把“登录后放行”的闭环退回假数据或裸日志。
    [TestClass]
    public sealed class AccountPanelUiContractTests
    {
        [TestMethod]
        public void AccountPanelUsesCloudCommandsAndPasswordStyle()
        {
            var panel = ReadSource("src", "Host", "NativePanels", "Panels", "AccountPanel.cs");
            var styles = ReadSource("src", "Host", "NativePanels", "Styles", "NativeFormStyles.xaml");
            StringAssert.Contains(panel, "class AccountPanel : NativeToolPanelBase");
            // 登录表单已搬到独立 Fluent 弹窗，面板只负责打开它，不再自己收发邮箱密码。
            StringAssert.Contains(panel, "FluentAuthWindowController.Show");
            StringAssert.Contains(panel, "Actions.CloudActivate");
            StringAssert.Contains(panel, "Actions.CloudStatus");
            StringAssert.Contains(panel, "Actions.CloudLogout");
            StringAssert.Contains(styles, "x:Key=\"MoyuPasswordBox\"");
            StringAssert.Contains(styles, "CaretBrush\" Value=\"{DynamicResource MoyuInputCaret}\"");
        }

        [TestMethod]
        public void FluentAuthWindowCoversLoginRegisterAndPasswordReset()
        {
            var code = ReadSource("src", "Host", "NativePanels", "Fluent", "Auth", "FluentAuthWindow.xaml.cs");
            var xaml = ReadSource("src", "Host", "NativePanels", "Fluent", "Auth", "FluentAuthWindow.xaml");
            // 三条链路都必须真的打到云端命令，不能被本地假数据顶替。
            StringAssert.Contains(code, "Actions.CloudLogin");
            StringAssert.Contains(code, "Actions.CloudRegister");
            StringAssert.Contains(code, "Actions.CloudPasswordResetRequest");
            StringAssert.Contains(code, "Actions.CloudPasswordResetConfirm");
            // 密码输入必须用 WPF-UI 的密码框（带显示/隐藏按钮），不能退回普通 TextBox。
            StringAssert.Contains(xaml, "<ui:PasswordBox");
            StringAssert.Contains(xaml, "RevealButtonEnabled=\"True\"");
        }

        [TestMethod]
        public void NativeWindowOffersAccountEntryForAuthorizationFailures()
        {
            var manager = ReadSource("src", "Host", "NativePanels", "NativeToolWindowManager.cs");
            var window = ReadSource("src", "Host", "NativePanels", "NativeToolWindow.cs");
            var status = ReadSource("src", "Host", "NativePanels", "Components", "MoyuStatusPresenter.cs");
            StringAssert.Contains(manager, "public const string Account = \"account\";");
            StringAssert.Contains(manager, "return new AccountPanel();");
            StringAssert.Contains(window, "ShowCloudAuthorizationAction()");
            StringAssert.Contains(window, "ErrorCodes.OnlineRequired");
            StringAssert.Contains(window, "ErrorCodes.EntitlementRequired");
            StringAssert.Contains(status, "public void SetInlineAction(FrameworkElement? action)");
        }

        [TestMethod]
        public void BrandAccountPageOpensRealPanelWithoutFakeAccountData()
        {
            var addon = ReadSource("src", "Host", "Addons", "AddonDockPanelHost.cs");
            StringAssert.Contains(addon, "new LauncherTool(NativeToolWindowManager.Account, \"我的账号\"");
            StringAssert.Contains(addon, "private void OpenAccountPanel()");
            StringAssert.Contains(addon, "NativeToolWindowManager.Account");
            Assert.IsFalse(addon.Contains("RUNINE"), "Brand account card must not show fake user name.");
            Assert.IsFalse(addon.Contains("133****8086"), "Brand account card must not show fake phone number.");
            Assert.IsFalse(addon.Contains("2512 天"), "Brand account card must not show fake membership age.");
        }

        [TestMethod]
        public void CloudCredentialsAreRedactedFromNativeCommandLogs()
        {
            var executor = ReadSource("src", "Host", "NativePanels", "NativeToolCommandExecutor.cs");
            StringAssert.Contains(executor, "IndexOf(\"password\"");
            StringAssert.Contains(executor, "IndexOf(\"activationCode\"");
            StringAssert.Contains(executor, "logPayload[property.Name] = \"<redacted>\";");
        }

        private static string ReadSource(params string[] relativeParts)
        {
            var root = AppDomain.CurrentDomain.BaseDirectory;
            for (var i = 0; i < 10; i++)
            {
                var candidate = Path.Combine(root, Path.Combine(relativeParts));
                if (File.Exists(candidate))
                {
                    return File.ReadAllText(candidate);
                }

                root = Path.GetFullPath(Path.Combine(root, ".."));
            }

            Assert.Fail("Unable to locate source file: " + Path.Combine(relativeParts));
            return string.Empty;
        }
    }
}
