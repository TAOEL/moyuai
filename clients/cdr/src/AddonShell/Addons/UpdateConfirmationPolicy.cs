using System.Windows;

namespace Moyu.Cdr.AddonShell.Addons
{
    // 只把 MessageBox 的“是”视为安装确认。WPF 在点否、关闭窗口、
    // Escape 等取消路径上返回 No/None/Cancel（取决于按钮配置），
    // 一律不得落到安装。
    public static class UpdateConfirmationPolicy
    {
        public static bool IsConfirmed(MessageBoxResult result)
        {
            return result == MessageBoxResult.Yes;
        }
    }
}
