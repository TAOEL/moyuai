using System;
using System.Windows;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal interface INativeToolFooterPanel
    {
        UIElement CreateFooterActions(Action<string, UIElement> openDrawer);
    }
}
