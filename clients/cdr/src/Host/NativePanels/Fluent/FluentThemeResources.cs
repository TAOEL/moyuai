using System;

namespace Moyu.Cdr.Host.NativePanels.Fluent
{
    /// <summary>
    /// Fluent 面板的深浅色配方地址。单独成类，便于窗口与测试直接取用，不必依赖 XAML 标记扩展。
    /// </summary>
    public static class FluentThemeResources
    {
        private static readonly Uri DarkSource =
            new Uri("/Moyu.Cdr.Host;component/NativePanels/Fluent/FluentResources.xaml", UriKind.RelativeOrAbsolute);

        private static readonly Uri LightSource =
            new Uri("/Moyu.Cdr.Host;component/NativePanels/Fluent/FluentResourcesLight.xaml", UriKind.RelativeOrAbsolute);

        /// <summary>当前应使用的资源配方地址。</summary>
        public static Uri CurrentSource
        {
            get { return NativePanelResourceLoader.CurrentTheme == NativePanelThemeMode.Light ? LightSource : DarkSource; }
        }
    }
}
