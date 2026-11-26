using System;
using System.Threading;
using System.Windows;

namespace Moyu.Cdr.Host.NativePanels
{
    /// <summary>
    /// Windows 剪贴板在其它进程占用时会抛 COMException。
    /// 参考 CdrCloudPlugin SDK 的 SafeSetClipboardText 思路：有限次重试 + 间隔等待，避免一次失败就报错。
    /// </summary>
    internal static class ClipboardRetry
    {
        private const int DefaultRetries = 5;
        private const int DefaultDelayMs = 100;

        public static bool TryGetText(out string text)
        {
            text = string.Empty;
            for (var attempt = 0; attempt < DefaultRetries; attempt++)
            {
                try
                {
                    if (!Clipboard.ContainsText())
                    {
                        return false;
                    }

                    text = Clipboard.GetText();
                    return !string.IsNullOrEmpty(text);
                }
                catch (Exception)
                {
                    if (attempt == DefaultRetries - 1)
                    {
                        return false;
                    }

                    Thread.Sleep(DefaultDelayMs);
                }
            }

            return false;
        }

        public static bool TrySetText(string text)
        {
            for (var attempt = 0; attempt < DefaultRetries; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch (Exception)
                {
                    if (attempt == DefaultRetries - 1)
                    {
                        return false;
                    }

                    Thread.Sleep(DefaultDelayMs);
                }
            }

            return false;
        }
    }
}
