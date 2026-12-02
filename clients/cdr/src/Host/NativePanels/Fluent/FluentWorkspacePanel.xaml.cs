using System.Windows;
using System.Windows.Controls;
using Moyu.Cdr.Host.NativePanels.Fluent.Pages;

namespace Moyu.Cdr.Host.NativePanels.Fluent
{
    /// <summary>
    /// 基于 WPF-UI 4.3.0 的单栏工作台面板。
    /// 只包含新面板自身，不接管现有 NativeToolWindow 体系，方便单独验证与回退。
    /// </summary>
    public partial class FluentWorkspacePanel : UserControl
    {
        private bool _navigated;

        public FluentWorkspacePanel()
        {
            InitializeComponent();

            // Snackbar 不会因为放了 Presenter 就自动可用，必须把 Presenter 交给服务实例。
            FluentSnackbar.Attach(SnackbarPresenter);

            Loaded += OnPanelLoaded;
        }

        private void OnPanelLoaded(object sender, RoutedEventArgs e)
        {
            // 首次加载落在工作台页；后续切换由 NavigationView 自己维护。
            if (_navigated)
            {
                return;
            }

            _navigated = true;
            RootNavigation.Navigate(typeof(WorkspacePage));
        }
    }
}
