using System;
using System.Windows.Markup;

namespace Moyu.Cdr.Host.NativePanels.Fluent
{
    /// <summary>
    /// 按当前面板主题返回 Fluent 资源配方地址。
    /// 页面由 NavigationView 反射创建，来不及在代码里逐个注入字典，所以用标记扩展在 XAML 解析时决定深浅色。
    /// </summary>
    public sealed class FluentThemeSourceExtension : MarkupExtension
    {
        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            return FluentThemeResources.CurrentSource;
        }
    }
}
