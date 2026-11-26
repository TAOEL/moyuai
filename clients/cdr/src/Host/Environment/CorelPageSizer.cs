using System;
using System.Globalization;
using System.Reflection;

namespace Moyu.Cdr.Host.Environment
{
    /// <summary>
    /// 页面尺寸写入工具。
    /// COM 的 Page 对象在 C# 反射中拿不到 SizeWidth 属性，必须走 InvokeMember 或 dynamic 命名访问；
    /// 早期实现把这类写入错误地落到了 Size，导致横幅页面始终停留在 A4。
    /// </summary>
    internal static class CorelPageSizer
    {
        public static bool TryApplySize(object? page, double widthMm, double heightMm)
        {
            if (page == null || widthMm <= 0 || heightMm <= 0)
            {
                return false;
            }

            var widthOk = TrySet(page, "SizeWidth", widthMm);
            var heightOk = TrySet(page, "SizeHeight", heightMm);
            if (widthOk && heightOk)
            {
                return true;
            }

            try
            {
                dynamic dynamicPage = page;
                dynamicPage.SetSize(widthMm, heightMm);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TrySet(object? target, string propertyName, double value)
        {
            return ComNumberPropertySetter.TrySet(target, propertyName, value);
        }
    }
}
