using System;
using System.Threading;
using System.Windows.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Host.NativePanels;
using Moyu.Cdr.Host.NativePanels.Fluent;

namespace Moyu.Cdr.Tests
{
    /// <summary>
    /// 深浅色切换的闸门：保证面板在两种主题下都加载到对应令牌，且强调色仍是品牌绿。
    /// 覆盖点是"资源配方选择"和"令牌取值"，不涉及 CorelDRAW。
    /// </summary>
    [TestClass]
    public sealed class FluentThemeTests
    {
        [TestMethod]
        public void ThemeSourceFollowsCurrentTheme()
        {
            var original = NativePanelResourceLoader.CurrentTheme;
            try
            {
                NativePanelResourceLoader.SetTheme(NativePanelThemeMode.Dark);
                StringAssert.EndsWith(FluentThemeResources.CurrentSource.OriginalString, "FluentResources.xaml");

                NativePanelResourceLoader.SetTheme(NativePanelThemeMode.Light);
                StringAssert.EndsWith(FluentThemeResources.CurrentSource.OriginalString, "FluentResourcesLight.xaml");
            }
            finally
            {
                NativePanelResourceLoader.SetTheme(original);
            }
        }

        [TestMethod]
        public void PanelUsesTokensOfRequestedTheme()
        {
            AssertPanelTokens(NativePanelThemeMode.Light, "#FFEDEDED");
            AssertPanelTokens(NativePanelThemeMode.Dark, "#FF111111");
        }

        private static void AssertPanelTokens(NativePanelThemeMode theme, string expectedBackground)
        {
            var original = NativePanelResourceLoader.CurrentTheme;
            Color? background = null;
            Color? accent = null;
            Exception? captured = null;

            var thread = new Thread(() =>
            {
                try
                {
                    NativePanelResourceLoader.SetTheme(theme);

                    var panel = new FluentWorkspacePanel();
                    background = (panel.Resources["MoyuBgBase"] as SolidColorBrush)?.Color;
                    accent = (panel.Resources["AccentFillColorDefaultBrush"] as SolidColorBrush)?.Color;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    NativePanelResourceLoader.SetTheme(original);
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "面板加载超时。");
            Assert.IsNull(captured, captured?.ToString());
            Assert.IsNotNull(background, $"主题 {theme} 下未取到 MoyuBgBase。");
            Assert.AreEqual(expectedBackground, background.Value.ToString(), $"主题 {theme} 的页面底色不符。");
            Assert.IsNotNull(accent, $"主题 {theme} 下未取到强调色桥接画刷。");
            Assert.AreEqual("#FF07C160", accent.Value.ToString(), $"主题 {theme} 的强调色应桥接到品牌绿。");
        }
    }
}
