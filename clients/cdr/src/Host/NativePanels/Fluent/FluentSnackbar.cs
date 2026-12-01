using System;
using Wpf.Ui;
using Wpf.Ui.Controls;

namespace Moyu.Cdr.Host.NativePanels.Fluent
{
    /// <summary>
    /// 面板级的提示条入口。WPF-UI 的 Snackbar 必须先绑定一个 Presenter 才能显示，
    /// 这里做成单例，避免每个页面各持一份服务导致提示条互相覆盖。
    /// </summary>
    internal static class FluentSnackbar
    {
        private static readonly SnackbarService Service = new SnackbarService();

        private static SnackbarPresenter? _presenter;

        internal static void Attach(SnackbarPresenter presenter)
        {
            if (presenter is null)
            {
                throw new ArgumentNullException(nameof(presenter));
            }

            _presenter = presenter;
            Service.SetSnackbarPresenter(presenter);
        }

        internal static void Show(string title, string message)
        {
            // 没有 Presenter 时静默跳过：面板可能还没进入可视树，此时弹提示会直接抛异常。
            if (_presenter is null)
            {
                return;
            }

            Service.Show(
                title,
                message,
                ControlAppearance.Secondary,
                new SymbolIcon(SymbolRegular.Checkmark24),
                TimeSpan.FromSeconds(3));
        }
    }
}
