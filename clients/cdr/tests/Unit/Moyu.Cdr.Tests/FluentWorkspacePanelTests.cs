using System;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Host.NativePanels.Fluent;
using Wpf.Ui.Controls;

namespace Moyu.Cdr.Tests
{
    /// <summary>
    /// Fluent 工作台面板的加载冒烟：只验证 XAML 能加载、导航控件与 5 个模块存在，
    /// 不涉及 CorelDRAW 文档操作。
    /// </summary>
    [TestClass]
    public sealed class FluentWorkspacePanelTests
    {
        [TestMethod]
        public void PanelLoadsNavigationViewWithFiveMenuItems()
        {
            Exception? captured = null;
            NavigationView? navigationView = null;
            var menuCount = 0;

            var thread = new Thread(() =>
            {
                try
                {
                    var panel = new FluentWorkspacePanel();
                    navigationView = panel.FindName("RootNavigation") as NavigationView;
                    menuCount = navigationView?.MenuItems.Count ?? 0;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "面板加载超时。");
            Assert.IsNull(captured, captured?.ToString());
            Assert.IsNotNull(navigationView, "面板 XAML 未生成 NavigationView。");
            Assert.AreEqual(5, menuCount, "横向导航应有 5 个模块。");
        }
    }
}
