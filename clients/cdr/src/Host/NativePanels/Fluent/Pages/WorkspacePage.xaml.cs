using System.Windows;
using System.Windows.Controls;

namespace Moyu.Cdr.Host.NativePanels.Fluent.Pages
{
    /// <summary>
    /// 工作台首页：顶部品牌区 + 数据概览 + 三列快捷入口 + 底部状态。
    /// 目前所有工具卡只弹提示条，不调用 CorelDRAW 执行接口。
    /// </summary>
    public partial class WorkspacePage : Page
    {
        public WorkspacePage()
        {
            InitializeComponent();
        }

        private void OnToolActionClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is string toolName)
            {
                FluentSnackbar.Show("示例入口", $"「{toolName}」尚未接入 CorelDRAW 执行接口。");
            }
        }
    }
}
